using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Operations;

/// <summary>
/// Người có quyền đặc biệt sửa Sản lượng của kỳ đã khóa (UC-46, PB-48, TASK-87). Kỳ vẫn khóa nhưng phải đối soát lại,
/// Bảng thanh toán đã lập từ kỳ không bị đổi (PAY-02, PAY-05).
/// Thiết kế: docs/sequence-diagram/uc-46-adjust-locked-production-volume.md.
/// </summary>
[ApiController]
[Route("api/v1/production-volumes/{volumeId:guid}")]
[RequirePermission(Permissions.VolumeAdjustLocked)]
public sealed class LockedVolumeAdjustmentController(AppDbContext db, ICurrentUser currentUser, TimeProvider clock) : ControllerBase
{
    private const int MaxReasonLength = 500;

    private static readonly string[] ClosedSheetStatuses =
    [
        PaymentSheetApprovalHandler.RejectedStatus,
        PaymentSheetSigningDocumentHandler.ExpiredStatus,
    ];

    [HttpGet("adjustment-context")]
    public async Task<IActionResult> GetContext(Guid volumeId, CancellationToken ct)
    {
        var row = await (
            from volume in db.Set<ProductionVolume>().AsNoTracking()
            join period in db.Set<ProductionPeriod>() on volume.PeriodId equals period.Id
            join contract in db.Set<Contract>() on period.ContractId equals contract.Id
            join service in db.Set<Service>() on volume.ServiceId equals service.Id
            where volume.Id == volumeId
            select new
            {
                Volume = volume,
                Period = period,
                ContractCode = contract.Code,
                ServiceCode = service.Code,
                ServiceName = service.Name,
                AdjustedByName = db.Set<User>().Where(u => u.Id == volume.AdjustedBy).Select(u => u.FullName).FirstOrDefault(),
            })
            .SingleOrDefaultAsync(ct);

        if (row is null) return VolumeNotFound();
        if (!row.Period.IsLocked) return PeriodNotLocked(row.Period);

        return Ok(new LockedVolumeAdjustmentContext(
            row.Volume.Id,
            row.Period.Id,
            row.Period.PeriodName,
            row.ContractCode,
            row.Period.ReconciliationStatus,
            row.ServiceCode,
            row.ServiceName,
            row.Volume.OccurrenceDate.UtcDateTime.ToString(ProductionVolumeRules.DateFormat, CultureInfo.InvariantCulture),
            row.Volume.DocumentNumber,
            row.Volume.Unit,
            row.Volume.Quantity,
            row.Volume.PreviousQuantity,
            row.Volume.AdjustmentReason,
            row.AdjustedByName,
            row.Volume.AdjustedAt,
            await AffectedSheetsAsync(row.Period.Id, ct)));
    }

    [HttpPut("adjust-locked")]
    public async Task<IActionResult> Adjust(Guid volumeId, [FromBody] AdjustLockedVolumeRequest request, CancellationToken ct)
    {
        var errors = Validate(request);
        if (errors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(errors) { Title = "Thông tin điều chỉnh sản lượng không hợp lệ" });
        }

        var newQuantity = request.NewQuantity!.Value;
        var reason = request.Reason!.Trim();
        var now = clock.GetUtcNow();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Cùng khóa với lập Bảng thanh toán và Hồ sơ điều chỉnh (PaymentSheetsController): bảng lập đồng thời
        // hoặc xuất hiện trong cảnh báo dưới đây, hoặc đọc được kỳ đã chuyển Chờ đối soát lại.
        await PaymentSheetCreationLock.AcquireAsync(db, ct);

        var periodId = await db.Set<ProductionVolume>().Where(v => v.Id == volumeId).Select(v => (Guid?)v.PeriodId).SingleOrDefaultAsync(ct);
        if (periodId is null) return VolumeNotFound();

        // Khóa dòng kỳ trước khi đọc sản lượng để hai lần sửa đồng thời không ghi đè số cũ của nhau.
        var period = await ProductionPeriodConcurrency.LockPeriodForUpdateAsync(db, periodId.Value, ct);
        if (period is null) return VolumeNotFound();
        if (!period.IsLocked) return PeriodNotLocked(period);

        foreach (var trackedVolume in db.ChangeTracker.Entries<ProductionVolume>().Where(e => e.Entity.Id == volumeId).ToList())
        {
            trackedVolume.State = EntityState.Detached;
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM production_volumes WHERE id = {volumeId} FOR UPDATE", ct);
        var volume = await db.Set<ProductionVolume>().SingleAsync(v => v.Id == volumeId, ct);
        if (volume.Quantity != request.ExpectedQuantity)
        {
            return ConflictProblem(
                "Sản lượng vừa được người khác thay đổi",
                "Số lượng hiện tại khác số bạn đang xem. Vui lòng tải lại trước khi điều chỉnh.",
                "VolumeChanged");
        }

        if (volume.Quantity == newQuantity)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["newQuantity"] = ["Số lượng mới phải khác số lượng hiện tại."],
            }));
        }

        var sheets = await AffectedSheetsAsync(period.Id, ct);
        if (sheets.Count > 0 && !request.AcknowledgePaymentSheets)
        {
            var problem = NewProblem(
                "Kỳ đã được dùng để lập Bảng thanh toán",
                $"Kỳ \"{period.PeriodName}\" đã dùng để lập {string.Join(", ", sheets.Select(s => s.Code))}. Hãy xem cảnh báo và xác nhận trước khi tiếp tục.",
                "PaymentSheetsAffected");
            problem.Extensions["paymentSheets"] = sheets;
            return Conflict(problem);
        }

        var previousQuantity = volume.Quantity;
        var previousStatus = period.ReconciliationStatus;
        volume.PreviousQuantity = previousQuantity;
        volume.Quantity = newQuantity;
        volume.AdjustmentReason = reason;
        volume.AdjustedBy = currentUser.Id;
        volume.AdjustedAt = now;

        period.ReconciliationStatus = ReconciliationStatuses.PendingReReconciliation;
        period.ReconciliationLog = AppendLog(period.ReconciliationLog, previousStatus, reason, now);
        period.UpdatedAt = now;

        var info = await (
            from contract in db.Set<Contract>().AsNoTracking()
            from service in db.Set<Service>()
            where contract.Id == period.ContractId && service.Id == volume.ServiceId
            select new { ContractCode = contract.Code, ServiceCode = service.Code })
            .SingleAsync(ct);

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = currentUser.Id,
            Action = "AdjustLockedProductionVolume",
            EntityType = nameof(ProductionVolume),
            EntityId = volume.Id,
            EntityCode = info.ContractCode,
            StatusBefore = previousStatus,
            StatusAfter = period.ReconciliationStatus,
            Note = reason,
            ChangesJson = JsonSerializer.Serialize(new
            {
                quantity = new { old = previousQuantity, @new = newQuantity },
                affectedPaymentSheets = new { @new = string.Join(", ", sheets.Select(s => s.Code)) },
            }),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            CreatedAt = now,
        });

        var recipients = await RecipientsAsync(ct);
        var change = string.Create(
            CultureInfo.GetCultureInfo("vi-VN"),
            $"Dịch vụ {info.ServiceCode}, kỳ \"{period.PeriodName}\" (hợp đồng {info.ContractCode}): {previousQuantity:#,##0.####} thành {newQuantity:#,##0.####} {volume.Unit}. Lý do: {reason}.");
        foreach (var recipient in recipients)
        {
            db.Add(new Notification
            {
                Id = Guid.NewGuid(),
                RecipientUserId = recipient.Id,
                Title = $"Điều chỉnh sản lượng kỳ đã khóa {period.PeriodName} ({info.ContractCode})",
                Message = $"{change} {(recipient.IsAccountant ? DescribeForAccountant(sheets) : "Hãy gửi lại bảng kê để khách hàng đối soát.")}",
                NotificationType = "LockedProductionVolumeAdjusted",
                RelatedEntityType = nameof(ProductionPeriod),
                RelatedEntityId = period.Id,
                CreatedAt = now,
            });
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return Ok(new AdjustLockedVolumeResult(
            volume.Id,
            previousQuantity,
            newQuantity,
            reason,
            currentUser.Id,
            now,
            period.IsLocked,
            period.ReconciliationStatus,
            recipients.Count,
            sheets));
    }

    private static Dictionary<string, string[]> Validate(AdjustLockedVolumeRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.NewQuantity is not { } quantity)
        {
            errors["newQuantity"] = ["Vui lòng nhập số lượng mới."];
        }
        else if (quantity < 0
            || quantity >= ProductionVolumeRules.QuantityLimit
            || decimal.Round(quantity, ProductionVolumeRules.QuantityScale) != quantity)
        {
            errors["newQuantity"] = [$"Số lượng không được âm và có tối đa {ProductionVolumeRules.QuantityScale} chữ số thập phân."];
        }

        if (request.ExpectedQuantity is null)
        {
            errors["expectedQuantity"] = ["Thiếu số lượng hiện tại. Vui lòng tải lại bản ghi."];
        }

        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            errors["reason"] = ["Vui lòng nhập lý do điều chỉnh."];
        }
        else if (reason.Length > MaxReasonLength)
        {
            errors["reason"] = [$"Lý do điều chỉnh tối đa {MaxReasonLength} ký tự."];
        }

        return errors;
    }

    /// <summary>Bảng còn giá trị của kỳ. Bảng hủy không có dòng dịch vụ nên không phụ thuộc sản lượng.</summary>
    private async Task<IReadOnlyList<AffectedPaymentSheet>> AffectedSheetsAsync(Guid periodId, CancellationToken ct)
    {
        var sheets = await db.Set<PaymentSheet>().AsNoTracking()
            .Where(s => s.PeriodId == periodId
                && !ClosedSheetStatuses.Contains(s.Status)
                && s.AdjustmentKind != PaymentSheetAdjustmentKinds.Cancellation)
            .OrderBy(s => s.Code)
            .Select(s => new
            {
                s.Id,
                s.Code,
                s.Status,
                s.IsAdjustment,
                HasOpenAdjustment = db.Set<PaymentSheet>().Any(a => a.OriginalPaymentSheetId == s.Id
                    && a.IsAdjustment
                    && !PaymentSheetAdjustments.ClosedStatuses.Contains(a.Status)),
            })
            .ToListAsync(ct);
        return sheets
            .Select(s => new AffectedPaymentSheet(s.Id, s.Code, s.Status, RequiredActionFor(s.Status, s.IsAdjustment, s.HasOpenAdjustment)))
            .ToList();
    }

    /// <summary>Chỉ hướng dẫn việc Kế toán làm được: khớp điều kiện lập hồ sơ ở <see cref="PaymentSheetAdjustments"/> (UC-43).</summary>
    private static string RequiredActionFor(string status, bool isAdjustment, bool hasOpenAdjustment) => status switch
    {
        PaymentSheetSigningDocumentHandler.SigningStatus => AffectedPaymentSheetActions.CancelSigning,
        PaymentSheetSigningDocumentHandler.PublishedStatus => AffectedPaymentSheetActions.ContactAccounting,
        PaymentSheetSigningDocumentHandler.ApprovedStatus or PaymentSheetSigningDocumentHandler.SigningCompleteStatus =>
            isAdjustment ? AffectedPaymentSheetActions.ReviewAdjustmentSheet
            : hasOpenAdjustment ? AffectedPaymentSheetActions.ResolveOpenAdjustment
            : AffectedPaymentSheetActions.CreateAdjustment,
        _ => AffectedPaymentSheetActions.Recalculate,
    };

    private static string DescribeForAccountant(IReadOnlyList<AffectedPaymentSheet> sheets) =>
        sheets.Count == 0
            ? "Kỳ chưa đủ điều kiện lập Bảng thanh toán cho tới khi khách hàng đồng ý lại."
            : "Bảng thanh toán bị ảnh hưởng: " + string.Join("; ", sheets.Select(s => $"{s.Code} ({s.RequiredAction switch
            {
                AffectedPaymentSheetActions.CreateAdjustment => "đã duyệt hoặc đã ký, cần lập hồ sơ điều chỉnh",
                AffectedPaymentSheetActions.CancelSigning => "đang ký, cần hủy phiên ký rồi tính lại sau khi khách hàng đồng ý lại",
                AffectedPaymentSheetActions.ResolveOpenAdjustment => "đang có hồ sơ điều chỉnh / hủy chưa xong, cần xử lý hồ sơ đó trước",
                AffectedPaymentSheetActions.ReviewAdjustmentSheet => "là bảng điều chỉnh đã duyệt hoặc đã ký, hệ thống chưa hỗ trợ điều chỉnh tiếp nên cần rà soát thủ công",
                AffectedPaymentSheetActions.ContactAccounting => "đã phát hành, cần rà soát công nợ",
                _ => "tính lại sau khi khách hàng đồng ý lại",
            }})")) + ".";

    /// <summary>Theo vai trò hoặc phòng ban, cùng điều kiện với thông báo đối soát và khóa kỳ (UC-36, UC-37).</summary>
    private async Task<List<Recipient>> RecipientsAsync(CancellationToken ct) =>
        await db.Set<User>().AsNoTracking()
            .Where(u => u.Status == UserStatuses.Active
                && u.Id != currentUser.Id
                && (RoleCodes.KhaiThacRoles.Contains(u.Role.Code)
                    || RoleCodes.KeToanRoles.Contains(u.Role.Code)
                    || u.DepartmentId == IdentitySeed.Departments.KhaiThac.Id
                    || u.DepartmentId == IdentitySeed.Departments.KeToan.Id))
            .Select(u => new Recipient(
                u.Id,
                RoleCodes.KeToanRoles.Contains(u.Role.Code) || u.DepartmentId == IdentitySeed.Departments.KeToan.Id))
            .ToListAsync(ct);

    private string AppendLog(string? raw, string previousStatus, string reason, DateTimeOffset now)
    {
        var log = JsonNode.Parse(string.IsNullOrWhiteSpace(raw) ? "[]" : raw) as JsonArray ?? [];
        log.Add(new JsonObject
        {
            ["action"] = "LockedVolumeAdjusted",
            ["previousStatus"] = previousStatus,
            ["newStatus"] = ReconciliationStatuses.PendingReReconciliation,
            ["reason"] = reason,
            ["by"] = currentUser.Id,
            ["at"] = now,
        });
        return log.ToJsonString();
    }

    private NotFoundObjectResult VolumeNotFound() => NotFound(new ProblemDetails
    {
        Title = "Không tìm thấy bản ghi sản lượng",
        Status = StatusCodes.Status404NotFound,
    });

    private ConflictObjectResult PeriodNotLocked(ProductionPeriod period) => ConflictProblem(
        "Kỳ sản lượng chưa khóa",
        $"Kỳ \"{period.PeriodName}\" chưa khóa. Hãy dùng chức năng điều chỉnh sản lượng thông thường.",
        "PeriodNotLocked");

    private ConflictObjectResult ConflictProblem(string title, string detail, string reason) =>
        Conflict(NewProblem(title, detail, reason));

    private static ProblemDetails NewProblem(string title, string detail, string reason) => new()
    {
        Title = title,
        Detail = detail,
        Status = StatusCodes.Status409Conflict,
        Extensions = { ["reason"] = reason },
    };

    private sealed record Recipient(Guid Id, bool IsAccountant);
}
