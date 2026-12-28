using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Billing;

[ApiController]
[Route("api/v1/payment-sheets")]
public sealed class PaymentSheetsController(
    AppDbContext db,
    ICurrentUser user,
    TimeProvider clock,
    PaymentSheetOperations operations,
    PaymentSheetAdjustments adjustments,
    PaymentSheetSigningDocumentHandler sheets,
    PaymentSheetPublishingService publishing,
    IApprovalService approvals) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.SettlementView)]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await operations.ListAsync(ct));

    [HttpGet("lookups")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> Lookups(CancellationToken ct) =>
        Ok(await operations.LookupsAsync(ct));

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.SettlementView)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var detail = await operations.DetailAsync(id, ct);
        return detail is null ? NotFound() : Ok(detail);
    }

    [HttpPost("preview")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> Preview([FromBody] PaymentSheetCalculationRequest request, CancellationToken ct)
    {
        var result = await operations.ComputePreviewAsync(request, ct);
        if (!result.Succeeded) return ToErrorResponse(result);
        return Ok(result.Preview);
    }

    // UC-38, PB-40, PAY-01, PAY-02, PAY-03, ADR 0018:
    // Tái kiểm tra và tái tính từ nguồn trong transaction, chống double submit qua Idempotency-Key.
    [HttpPost]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> Create(
        [FromBody] PaymentSheetCalculationRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken ct)
    {
        if (!Guid.TryParse(idempotencyKey, out var key) || key == Guid.Empty)
        {
            return BadRequest(new { title = "Idempotency-Key phải là UUID, giữ nguyên khóa khi thử lưu lại." });
        }

        var requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { request.CustomerId, request.ContractId, request.PeriodId }))));

        var now = clock.GetUtcNow();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Serialize creation, idempotency check, and code allocation across concurrent requests,
        // and lock the production_periods row so concurrent period unlock/re-reconciliation cannot slip in.
        await PaymentSheetCreationLock.AcquireAsync(db, ct);
        if (request.PeriodId != Guid.Empty)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM production_periods WHERE id = {request.PeriodId} FOR UPDATE",
                ct);
        }

        var existingByKey = await db.Set<PaymentSheet>().AsNoTracking()
            .SingleOrDefaultAsync(ps => ps.CreatedBy == user.Id && ps.CreateKey == key, ct);
        if (existingByKey is not null)
        {
            if (string.Equals(existingByKey.CreateRequestHash, requestHash, StringComparison.Ordinal))
            {
                return Ok(await operations.DetailAsync(existingByKey.Id, ct));
            }

            return Conflict(new { title = "Khóa lưu đã được dùng cho nội dung khác. Hãy bắt đầu lần lưu mới." });
        }

        var calculation = await operations.ComputePreviewAsync(request, ct);
        if (!calculation.Succeeded) return ToErrorResponse(calculation);

        var preview = calculation.Preview!;
        var sheet = new PaymentSheet
        {
            Id = Guid.NewGuid(),
            Code = await NextCodeAsync(now, ct),
            CustomerId = preview.CustomerId,
            ContractId = preview.ContractId,
            PeriodId = preview.PeriodId,
            DocumentTypeId = DocumentTypeSeed.PaymentSheet.Id,
            IsAdjustment = false,
            Subtotal = preview.Subtotal,
            TotalTax = preview.TotalTax,
            GrandTotal = preview.GrandTotal,
            Status = "Draft",
            AssignedTo = user.Id,
            CreateKey = key,
            CreateRequestHash = requestHash,
            CreatedBy = user.Id,
            CreatedAt = now,
        };

        db.Add(sheet);
        AddLines(sheet.Id, preview.Lines);

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            EntityType = "PaymentSheet",
            EntityId = sheet.Id,
            EntityCode = sheet.Code,
            Action = "CreatePaymentSheet",
            StatusAfter = "Draft",
            Note = $"Tự lập bảng thanh toán {sheet.Code} cho kỳ {preview.PeriodName}",
            CreatedAt = now,
        });

        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();

            var racedByKey = await db.Set<PaymentSheet>().AsNoTracking()
                .SingleOrDefaultAsync(ps => ps.CreatedBy == user.Id && ps.CreateKey == key, ct);
            if (racedByKey is not null)
            {
                return string.Equals(racedByKey.CreateRequestHash, requestHash, StringComparison.Ordinal)
                    ? Ok(await operations.DetailAsync(racedByKey.Id, ct))
                    : Conflict(new { title = "Khóa lưu đã được dùng cho nội dung khác. Hãy bắt đầu lần lưu mới." });
            }

            var racedByPeriod = await db.Set<PaymentSheet>().AsNoTracking()
                .Where(ps => ps.PeriodId == preview.PeriodId && !ps.IsAdjustment)
                .Select(ps => new { ps.Id, ps.Code })
                .FirstOrDefaultAsync(ct);
            if (racedByPeriod is not null)
            {
                return Conflict(new
                {
                    title = $"Kỳ sản lượng \"{preview.PeriodName}\" đã có Bảng thanh toán ({racedByPeriod.Code}).",
                    existingPaymentSheetId = racedByPeriod.Id,
                    existingPaymentSheetCode = racedByPeriod.Code,
                });
            }

            throw;
        }

        var detail = await operations.DetailAsync(sheet.Id, ct);
        return CreatedAtAction(nameof(Get), new { id = sheet.Id }, detail);
    }

    /// <summary>Gửi duyệt Bảng thanh toán (UC-03, UC-41): chỉ người lập và chỉ khi Khách hàng đồng ý.</summary>
    [HttpPost("{id:guid}/submit")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> Submit(Guid id, CancellationToken ct)
    {
        var sheet = await db.Set<PaymentSheet>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct);
        if (sheet is null) return NotFound();
        if (sheet.CreatedBy != user.Id) return Forbid();

        var hasRunning = await HasOwnRunningApprovalAsync(id, ct);
        if (!hasRunning && sheet.Status != PaymentSheetApprovalHandler.CustomerAgreedStatus)
        {
            return Conflict(new { title = "Chỉ gửi duyệt được Bảng thanh toán đã được khách hàng đồng ý." });
        }

        if (!hasRunning)
        {
            if (await PaymentSheetValidation.IsPeriodPendingReReconciliationAsync(db, sheet.PeriodId, ct))
            {
                return Conflict(new { title = "Kỳ sản lượng vừa có thay đổi và đang chờ đối soát lại. Vui lòng đối soát lại trước khi gửi duyệt." });
            }

            var lines = await db.Set<PaymentSheetLine>().AsNoTracking()
                .Where(l => l.PaymentSheetId == sheet.Id)
                .ToListAsync(ct);
            var pay04 = await PaymentSheetValidation.ValidatePay04Async(db, sheet, lines, ct);
            if (!pay04.IsValid)
            {
                return BadRequest(new { title = pay04.ErrorMessage });
            }
        }

        try
        {
            await approvals.SubmitAsync(ApprovalSeed.PaymentSheetDocumentType, id, user.Id, ct);
        }
        catch (ApprovalForbiddenException)
        {
            return Forbid();
        }
        catch (Exception ex) when (ex is ApprovalValidationException or ApprovalConflictException or DbUpdateConcurrencyException)
        {
            // Lần gửi đồng thời có thể đã commit sau lần đọc đầu tiên của request này.
            db.ChangeTracker.Clear();
            if (!await HasOwnRunningApprovalAsync(id, ct))
            {
                return ex switch
                {
                    ApprovalValidationException => BadRequest(new { title = ex.Message }),
                    ApprovalConflictException => Conflict(new { title = ex.Message }),
                    _ => Conflict(new { title = "Bảng thanh toán vừa được cập nhật. Vui lòng tải lại." }),
                };
            }
        }

        return Ok(await operations.DetailAsync(id, ct));
    }

    [HttpPost("{id:guid}/adjustments/preview")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> PreviewAdjustment(
        Guid id, [FromBody] PaymentSheetAdjustmentPreviewRequest request, CancellationToken ct)
    {
        var result = await adjustments.ComputeAsync(id, request.AdjustmentKind, ct);
        return result.Preview is null ? ToErrorResponse(result) : Ok(result.Preview);
    }

    /// <summary>Lập Hồ sơ điều chỉnh / hủy từ bảng Đã duyệt hoặc Ký hoàn tất (UC-43, PAY-05); bảng gốc giữ nguyên.</summary>
    [HttpPost("{id:guid}/adjustments")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> CreateAdjustment(
        Guid id,
        [FromBody] PaymentSheetAdjustmentRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken ct)
    {
        if (!Guid.TryParse(idempotencyKey, out var key) || key == Guid.Empty)
        {
            return BadRequest(new { title = "Idempotency-Key phải là UUID, giữ nguyên khóa khi thử lưu lại." });
        }

        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 1000)
        {
            return BadRequest(new { title = "Vui lòng nhập lý do điều chỉnh / hủy, tối đa 1000 ký tự." });
        }

        var requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { OriginalPaymentSheetId = id, request.AdjustmentKind, Reason = reason }))));
        var now = clock.GetUtcNow();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Cùng khóa với Create vì dùng chung dãy mã; khóa thêm bảng gốc và kỳ sản lượng tương ứng để không chạy song song với gửi ký / đối soát lại.
        await PaymentSheetCreationLock.AcquireAsync(db, ct);
        await sheets.LockDocumentAsync(id, ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM production_periods WHERE id = (SELECT period_id FROM payment_sheets WHERE id = {id}) FOR UPDATE",
            ct);

        var existingByKey = await db.Set<PaymentSheet>().AsNoTracking()
            .SingleOrDefaultAsync(ps => ps.CreatedBy == user.Id && ps.CreateKey == key, ct);
        if (existingByKey is not null)
        {
            return existingByKey.CreateRequestHash == requestHash
                ? Ok(await operations.DetailAsync(existingByKey.Id, ct))
                : Conflict(new { title = "Khóa lưu đã được dùng cho nội dung khác. Hãy bắt đầu lần lưu mới." });
        }

        var result = await adjustments.ComputeAsync(id, request.AdjustmentKind, ct);
        if (result.Preview is not { } preview) return ToErrorResponse(result);

        var original = result.Original!;
        var sheet = new PaymentSheet
        {
            Id = Guid.NewGuid(),
            Code = await NextCodeAsync(now, ct),
            CustomerId = original.CustomerId,
            ContractId = original.ContractId,
            PeriodId = original.PeriodId,
            DocumentTypeId = original.DocumentTypeId,
            IsAdjustment = true,
            OriginalPaymentSheetId = original.Id,
            AdjustmentKind = preview.AdjustmentKind,
            AdjustmentReason = reason,
            Subtotal = preview.Subtotal,
            TotalTax = preview.TotalTax,
            GrandTotal = preview.GrandTotal,
            AssignedTo = user.Id,
            CreateKey = key,
            CreateRequestHash = requestHash,
            CreatedBy = user.Id,
            CreatedAt = now,
        };
        db.Add(sheet);
        AddLines(sheet.Id, preview.Lines);
        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            EntityType = "PaymentSheet",
            EntityId = sheet.Id,
            EntityCode = sheet.Code,
            Action = "CreatePaymentSheetAdjustment",
            StatusAfter = sheet.Status,
            Note = $"{(preview.AdjustmentKind == PaymentSheetAdjustmentKinds.Cancellation ? "Hủy" : "Điều chỉnh")} bảng gốc {original.Code}: {reason}",
            ChangesJson = JsonSerializer.Serialize(new { originalPaymentSheetId = original.Id }),
            CreatedAt = now,
        });

        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();

            var racedByKey = await db.Set<PaymentSheet>().AsNoTracking()
                .SingleOrDefaultAsync(ps => ps.CreatedBy == user.Id && ps.CreateKey == key, ct);
            if (racedByKey is not null)
            {
                return racedByKey.CreateRequestHash == requestHash
                    ? Ok(await operations.DetailAsync(racedByKey.Id, ct))
                    : Conflict(new { title = "Khóa lưu đã được dùng cho nội dung khác. Hãy bắt đầu lần lưu mới." });
            }

            if (await adjustments.FindOpenAsync(id, ct) is { } openAdjustment)
            {
                return Conflict(new
                {
                    title = $"Bảng thanh toán {original.Code} đang có hồ sơ điều chỉnh / hủy {openAdjustment.Code} chưa xử lý xong.",
                    existingAdjustmentId = openAdjustment.Id,
                    existingAdjustmentCode = openAdjustment.Code,
                });
            }

            throw;
        }

        return CreatedAtAction(nameof(Get), new { id = sheet.Id }, await operations.DetailAsync(sheet.Id, ct));
    }

    /// <summary>Phát hành bảng đã Ký hoàn tất: lưu bản PDF đã ký và tạo đúng một Công nợ (UC-42, PB-44).</summary>
    [HttpPost("{id:guid}/publish")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> Publish(Guid id, [FromBody] PublishPaymentSheetRequest request, CancellationToken ct)
    {
        var result = await publishing.PublishAsync(id, request.DueDate, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        if (result.StatusCode == StatusCodes.Status200OK) return Ok(await operations.DetailAsync(id, ct));

        return StatusCode(result.StatusCode, new
        {
            title = result.ErrorTitle,
            errors = result.DueDateError is null ? null : new { dueDate = new[] { result.DueDateError } },
            currentStatus = result.CurrentStatus,
            openAdjustmentId = result.OpenAdjustment?.Id,
            openAdjustmentCode = result.OpenAdjustment?.Code,
            receivable = result.Receivable,
        });
    }

    /// <summary>Tải bản PDF đã ký đã lưu khi phát hành (UC-42).</summary>
    [HttpGet("{id:guid}/signed-pdf")]
    [RequirePermission(Permissions.SettlementView)]
    public async Task<IActionResult> SignedPdf(Guid id, CancellationToken ct) =>
        await publishing.OpenSignedPdfAsync(id, ct) is var (content, file)
            ? File(content, file.ContentType, file.FileName)
            : NotFound(new { title = "Bảng thanh toán chưa phát hành hoặc không còn bản PDF đã ký." });

    /// <summary>Cấp mã TT-YYYY-NNNN kế tiếp; chỉ gọi khi đang giữ <see cref="PaymentSheetCreationLock"/>.</summary>
    private async Task<string> NextCodeAsync(DateTimeOffset now, CancellationToken ct)
    {
        var docTypePrefix = await db.Set<DocumentType>().AsNoTracking()
            .Where(d => d.Id == DocumentTypeSeed.PaymentSheet.Id)
            .Select(d => d.NumberPrefix)
            .SingleOrDefaultAsync(ct) ?? DocumentTypeSeed.PaymentSheet.NumberPrefix;

        var prefix = $"{docTypePrefix}-{now.Year}-";
        var existingCodes = await db.Set<PaymentSheet>().AsNoTracking()
            .Where(ps => ps.Code.StartsWith(prefix))
            .Select(ps => ps.Code)
            .ToListAsync(ct);
        var nextNumber = existingCodes
            .Select(c => int.TryParse(c[prefix.Length..], out var number) ? number : 0)
            .DefaultIfEmpty()
            .Max() + 1;
        return prefix + nextNumber.ToString("D4");
    }

    private void AddLines(Guid sheetId, IReadOnlyList<PaymentSheetLineItem> lines) =>
        db.AddRange(lines.Select(line => new PaymentSheetLine
        {
            Id = Guid.NewGuid(),
            PaymentSheetId = sheetId,
            ServiceId = line.ServiceId,
            PriceListId = line.PriceListId,
            Unit = line.Unit,
            Quantity = line.Quantity,
            UnitPrice = line.UnitPrice,
            LineTotal = line.LineTotal,
            TaxRate = line.TaxRate,
            TaxAmount = line.TaxAmount,
            PreviousQuantity = line.PreviousQuantity,
            PreviousUnitPrice = line.PreviousUnitPrice,
        }));

    private Task<bool> HasOwnRunningApprovalAsync(Guid id, CancellationToken ct) =>
        db.Set<ApprovalInstance>().AnyAsync(
            i => i.DocumentType == ApprovalSeed.PaymentSheetDocumentType
                && i.DocumentId == id
                && i.Status == ApprovalInstanceStatus.Running
                && i.SubmittedByUserId == user.Id,
            ct);

    private IActionResult ToErrorResponse(PaymentSheetCalculationResult result)
    {
        if (result.StatusCode == StatusCodes.Status409Conflict)
        {
            return Conflict(new
            {
                title = result.ErrorTitle,
                existingPaymentSheetId = result.ExistingPaymentSheetId,
                existingPaymentSheetCode = result.ExistingPaymentSheetCode,
            });
        }

        return BadRequest(new
        {
            title = result.ErrorTitle,
            missingPrices = result.MissingPrices,
        });
    }

    private ObjectResult ToErrorResponse(PaymentSheetAdjustmentResult result) =>
        StatusCode(result.StatusCode, new
        {
            title = result.ErrorTitle,
            existingAdjustmentId = result.Existing?.Id,
            existingAdjustmentCode = result.Existing?.Code,
        });

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
