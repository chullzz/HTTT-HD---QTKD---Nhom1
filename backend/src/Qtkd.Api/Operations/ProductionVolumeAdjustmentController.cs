using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Operations;

public sealed class AdjustProductionVolumeFormRequest
{
    public string? Quantity { get; set; }
    public string? DocumentNumber { get; set; }
    public string? DocumentDate { get; set; }
    public string? AdjustmentReason { get; set; }
    public string? ExpectedAdjustedAt { get; set; }
    public List<IFormFile>? Files { get; set; }
}

/// <summary>
/// UC-34, PB-36, TASK-84: Xem chi tiết và điều chỉnh bản ghi Sản lượng khi Kỳ sản lượng chưa khóa.
/// Bắt buộc nhập lý do, lưu lại số cũ (<c>PreviousQuantity</c>) và số mới, ghi Nhật ký hệ thống bất biến,
/// và hủy kết quả đối soát nếu kỳ đang ở trạng thái chờ khách hàng đối soát / đã đồng ý (UC-34 A8).
/// </summary>
[ApiController]
[Route("api/v1/production-volumes")]
public sealed class ProductionVolumeAdjustmentController(
    AppDbContext db,
    ICurrentUser currentUser,
    IAttachmentStorage storage,
    TimeProvider clock,
    ILogger<ProductionVolumeAdjustmentController> logger) : ControllerBase
{
    private const long MaxRequestBytes = (AttachmentRules.MaxFilesPerUpload * AttachmentRules.MaxFileSizeBytes) + (1024 * 1024);
    private const int MaxReasonLength = 500;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [HttpGet("{volumeId:guid}")]
    [RequirePermission(Permissions.VolumeView)]
    public async Task<IActionResult> GetDetail(Guid volumeId, CancellationToken cancellationToken)
    {
        var row = await (
            from volume in db.Set<ProductionVolume>().AsNoTracking()
            join period in db.Set<ProductionPeriod>().AsNoTracking() on volume.PeriodId equals period.Id
            join contract in db.Set<Contract>().AsNoTracking() on period.ContractId equals contract.Id
            join service in db.Set<Service>().AsNoTracking() on volume.ServiceId equals service.Id
            where volume.Id == volumeId
            select new { volume, period, contractCode = contract.Code, serviceCode = service.Code, serviceName = service.Name })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Không tìm thấy bản ghi sản lượng",
                Detail = "Bản ghi sản lượng không tồn tại hoặc đã bị xóa."
            });
        }

        var attachments = StoredAttachments.FromJson(row.volume.Attachments)
            .Select(a => new ProductionAttachmentInfo(a.Id, a.FileName, a.SizeBytes))
            .ToList();

        return Ok(new ProductionVolumeDetailDto(
            Id: row.volume.Id,
            PeriodId: row.volume.PeriodId,
            ContractId: row.period.ContractId,
            ContractCode: row.contractCode,
            PeriodName: row.period.PeriodName,
            PeriodStart: FormatDate(row.period.PeriodStart),
            PeriodEnd: FormatDate(row.period.PeriodEnd),
            IsLocked: row.period.IsLocked,
            ReconciliationStatus: row.period.ReconciliationStatus,
            ServiceId: row.volume.ServiceId,
            ServiceCode: row.serviceCode,
            ServiceName: row.serviceName,
            OccurrenceDate: FormatDate(row.volume.OccurrenceDate),
            Quantity: row.volume.Quantity,
            Unit: row.volume.Unit,
            DocumentNumber: row.volume.DocumentNumber,
            DocumentDate: row.volume.DocumentDate.HasValue ? FormatDate(row.volume.DocumentDate.Value) : null,
            PreviousQuantity: row.volume.PreviousQuantity,
            AdjustmentReason: row.volume.AdjustmentReason,
            AdjustedBy: row.volume.AdjustedBy,
            AdjustedAt: row.volume.AdjustedAt,
            Attachments: attachments,
            CreatedAt: row.volume.CreatedAt));
    }

    private sealed record ValidatedAdjustment(
        decimal Quantity,
        string DocumentNumber,
        DateOnly? DocumentDate,
        string Reason,
        DateTimeOffset? ExpectedStamp);

    [HttpPut("{volumeId:guid}")]
    [RequirePermission(Permissions.VolumeImport)]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<IActionResult> Adjust(
        Guid volumeId,
        [FromForm] AdjustProductionVolumeFormRequest request,
        CancellationToken cancellationToken)
    {
        var errors = ValidateInput(request, out var validated);
        var uploadedFiles = request.Files ?? [];
        if (uploadedFiles.Count > 0)
        {
            var fileProblems = ValidateUploadedFiles(uploadedFiles);
            if (fileProblems.Length > 0)
            {
                errors["files"] = fileProblems;
            }
        }

        if (errors.Count > 0 || validated is null)
        {
            return ValidationProblem(new ValidationProblemDetails(errors)
            {
                Title = "Thông tin điều chỉnh sản lượng không hợp lệ"
            });
        }

        var now = clock.GetUtcNow();
        var newlySavedAttachments = new List<StoredAttachment>();
        if (uploadedFiles.Count > 0)
        {
            foreach (var file in uploadedFiles)
            {
                var fileId = Guid.NewGuid();
                var stored = await storage.SaveAsync(fileId, file, cancellationToken);
                newlySavedAttachments.Add(new StoredAttachment(
                    Id: fileId,
                    FileName: Path.GetFileName(file.FileName),
                    ContentType: string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
                    SizeBytes: stored.SizeBytes,
                    ChecksumSha256: stored.ChecksumSha256,
                    StoragePath: stored.StoragePath,
                    UploadedById: currentUser.Id,
                    UploadedAt: now));
            }
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var periodId = await db.Set<ProductionVolume>().AsNoTracking()
                .Where(v => v.Id == volumeId)
                .Select(v => (Guid?)v.PeriodId)
                .SingleOrDefaultAsync(cancellationToken);

            if (periodId is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                DeleteFiles(newlySavedAttachments);
                return NotFound(new ProblemDetails
                {
                    Title = "Không tìm thấy bản ghi sản lượng",
                    Detail = "Bản ghi sản lượng không còn tồn tại."
                });
            }

            // Khóa hàng production_periods trước khi khóa và đọc volume để chặn race condition giữa 2 request sửa đồng thời hoặc Khóa kỳ (UC-37).
            var period = await ProductionPeriodConcurrency.LockPeriodForUpdateAsync(db, periodId.Value, cancellationToken);
            if (period is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                DeleteFiles(newlySavedAttachments);
                return NotFound(new ProblemDetails
                {
                    Title = "Không tìm thấy bản ghi sản lượng",
                    Detail = "Bản ghi sản lượng không còn tồn tại."
                });
            }

            foreach (var trackedVolume in db.ChangeTracker.Entries<ProductionVolume>().Where(e => e.Entity.Id == volumeId).ToList())
            {
                trackedVolume.State = EntityState.Detached;
            }

            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM production_volumes WHERE id = {volumeId} FOR UPDATE",
                cancellationToken);

            var volume = await db.Set<ProductionVolume>()
                .SingleOrDefaultAsync(v => v.Id == volumeId, cancellationToken);

            if (volume is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                DeleteFiles(newlySavedAttachments);
                return NotFound(new ProblemDetails
                {
                    Title = "Không tìm thấy bản ghi sản lượng",
                    Detail = "Bản ghi sản lượng không còn tồn tại."
                });
            }

            if (period.IsLocked)
            {
                await transaction.RollbackAsync(cancellationToken);
                DeleteFiles(newlySavedAttachments);
                return Conflict(new ProblemDetails
                {
                    Title = "Kỳ sản lượng đã khóa",
                    Detail = "Không thể sửa trực tiếp sản lượng khi kỳ đã khóa. Vui lòng dùng chức năng Điều chỉnh sau khóa kỳ (UC-46).",
                    Extensions = { ["reason"] = "PeriodLocked" }
                });
            }

            var currentStamp = volume.AdjustedAt ?? volume.CreatedAt;
            if (validated.ExpectedStamp.HasValue && Math.Abs((currentStamp - validated.ExpectedStamp.Value).TotalMilliseconds) > 1)
            {
                await transaction.RollbackAsync(cancellationToken);
                DeleteFiles(newlySavedAttachments);
                return Conflict(new ProblemDetails
                {
                    Title = "Dữ liệu sản lượng đã thay đổi",
                    Detail = "Bản ghi sản lượng vừa được người khác cập nhật. Vui lòng tải lại trước khi lưu.",
                    Extensions = { ["reason"] = "VolumeConflict" }
                });
            }

            var existingAttachments = StoredAttachments.FromJson(volume.Attachments);
            var existingDocDate = volume.DocumentDate.HasValue ? ToUtcMidnight(volume.DocumentDate.Value) : (DateTimeOffset?)null;
            var newDocDateUtc = validated.DocumentDate.HasValue ? ToUtcMidnight(validated.DocumentDate.Value) : (DateTimeOffset?)null;

            var quantityChanged = volume.Quantity != validated.Quantity;
            var docNumberChanged = !string.Equals(volume.DocumentNumber, validated.DocumentNumber, StringComparison.Ordinal);
            var docDateChanged = existingDocDate != newDocDateUtc;
            var attachmentsAdded = newlySavedAttachments.Count > 0;

            if (!quantityChanged && !docNumberChanged && !docDateChanged && !attachmentsAdded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
                {
                    ["quantity"] = ["Chưa có thay đổi nào so với dữ liệu hiện tại."]
                })
                {
                    Title = "Chưa có thay đổi để lưu"
                });
            }

            var oldQuantity = volume.Quantity;
            var oldDocNumber = volume.DocumentNumber;
            var oldDocDate = volume.DocumentDate.HasValue ? FormatDate(volume.DocumentDate.Value) : null;
            var oldAttachmentCount = existingAttachments.Count;

            if (quantityChanged)
            {
                volume.PreviousQuantity = oldQuantity;
                volume.Quantity = validated.Quantity;
            }

            volume.DocumentNumber = validated.DocumentNumber;
            volume.DocumentDate = newDocDateUtc;
            if (attachmentsAdded)
            {
                var mergedAttachments = new List<StoredAttachment>(existingAttachments);
                mergedAttachments.AddRange(newlySavedAttachments);
                if (mergedAttachments.Count > AttachmentRules.MaxFilesPerUpload)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    DeleteFiles(newlySavedAttachments);
                    return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
                    {
                        ["files"] = [$"Tổng số tệp chứng từ tối đa {AttachmentRules.MaxFilesPerUpload} tệp."]
                    }));
                }

                volume.Attachments = StoredAttachments.ToJson(mergedAttachments);
            }

            volume.AdjustmentReason = validated.Reason;
            volume.AdjustedBy = currentUser.Id;
            volume.AdjustedAt = now;

            var reconciliationReset = period.ApplyReconciliationReset("AdjustProductionVolume", validated.Reason, currentUser.Id, now);

            var finalAttachments = StoredAttachments.FromJson(volume.Attachments);
            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = currentUser.Id,
                Action = "AdjustProductionVolume",
                EntityType = nameof(ProductionVolume),
                EntityId = volume.Id,
                EntityCode = volume.DocumentNumber ?? period.PeriodName,
                Note = validated.Reason,
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
                ChangesJson = JsonSerializer.Serialize(new
                {
                    before = new
                    {
                        quantity = oldQuantity,
                        documentNumber = oldDocNumber,
                        documentDate = oldDocDate,
                        attachmentCount = oldAttachmentCount
                    },
                    after = new
                    {
                        quantity = volume.Quantity,
                        previousQuantity = volume.PreviousQuantity,
                        documentNumber = volume.DocumentNumber,
                        documentDate = volume.DocumentDate.HasValue ? FormatDate(volume.DocumentDate.Value) : null,
                        attachmentCount = finalAttachments.Count,
                        adjustmentReason = validated.Reason
                    }
                }, JsonOptions),
                CreatedAt = now
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var service = await db.Set<Service>().AsNoTracking()
                .Where(s => s.Id == volume.ServiceId)
                .Select(s => new { s.Code, s.Name })
                .SingleAsync(cancellationToken);

            var item = new ProductionVolumeItem(
                volume.Id,
                volume.PeriodId,
                volume.ServiceId,
                service.Code,
                service.Name,
                FormatDate(volume.OccurrenceDate),
                volume.Quantity,
                volume.Unit,
                volume.DocumentNumber,
                volume.DocumentDate.HasValue ? FormatDate(volume.DocumentDate.Value) : null,
                finalAttachments.Select(a => new ProductionAttachmentInfo(a.Id, a.FileName, a.SizeBytes)).ToList(),
                volume.CreatedAt,
                volume.PreviousQuantity,
                volume.AdjustmentReason,
                volume.AdjustedBy,
                volume.AdjustedAt);

            return Ok(new AdjustVolumeResult(
                Volume: item,
                ReconciliationReset: reconciliationReset,
                ReconciliationStatus: period.ReconciliationStatus,
                Message: reconciliationReset
                    ? "Đã điều chỉnh sản lượng và hủy bản kê đối soát cũ; vui lòng gửi lại đối soát cho Khách hàng."
                    : "Đã điều chỉnh số liệu sản lượng thành công."));
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            DeleteFiles(newlySavedAttachments);
            throw;
        }
    }

    private static Dictionary<string, string[]> ValidateInput(
        AdjustProductionVolumeFormRequest request,
        out ValidatedAdjustment? validated)
    {
        var errors = new Dictionary<string, string[]>();
        decimal quantity = 0;
        DateOnly? docDate = null;
        DateTimeOffset? expectedStamp = null;

        var reason = request.AdjustmentReason?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(reason))
        {
            errors["adjustmentReason"] = ["Vui lòng nhập lý do điều chỉnh sản lượng."];
        }
        else if (reason.Length > MaxReasonLength)
        {
            errors["adjustmentReason"] = [$"Lý do điều chỉnh tối đa {MaxReasonLength} ký tự."];
        }

        if (string.IsNullOrWhiteSpace(request.Quantity)
            || !decimal.TryParse(request.Quantity.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out quantity)
            || quantity < 0
            || quantity >= ProductionVolumeRules.QuantityLimit
            || decimal.Round(quantity, ProductionVolumeRules.QuantityScale) != quantity)
        {
            errors["quantity"] = ["Số lượng không được âm và tối đa 4 chữ số thập phân."];
        }

        var docNumber = request.DocumentNumber?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(docNumber))
        {
            errors["documentNumber"] = ["Vui lòng nhập số chứng từ."];
        }
        else if (docNumber.Length > ProductionVolumeRules.MaxDocumentNumberLength)
        {
            errors["documentNumber"] = [$"Số chứng từ tối đa {ProductionVolumeRules.MaxDocumentNumberLength} ký tự."];
        }

        if (!string.IsNullOrWhiteSpace(request.DocumentDate))
        {
            if (DateOnly.TryParseExact(request.DocumentDate.Trim(), ProductionVolumeRules.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
            {
                docDate = parsedDate;
            }
            else
            {
                errors["documentDate"] = ["Ngày chứng từ không đúng định dạng yyyy-MM-dd."];
            }
        }

        if (!string.IsNullOrWhiteSpace(request.ExpectedAdjustedAt)
            && DateTimeOffset.TryParse(request.ExpectedAdjustedAt.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedStamp))
        {
            expectedStamp = parsedStamp;
        }

        validated = errors.Count == 0
            ? new ValidatedAdjustment(quantity, docNumber, docDate, reason, expectedStamp)
            : null;

        return errors;
    }

    private static string[] ValidateUploadedFiles(IReadOnlyList<IFormFile> files)
    {
        var problems = new List<string>();
        if (files.Count > AttachmentRules.MaxFilesPerUpload)
        {
            problems.Add($"Tối đa {AttachmentRules.MaxFilesPerUpload} tệp chứng từ.");
        }

        foreach (var file in files)
        {
            var name = AttachmentRules.SafeFileName(file.FileName);
            if (file.Length == 0)
            {
                problems.Add($"Tệp \"{name}\" rỗng.");
            }
            else if (file.Length > AttachmentRules.MaxFileSizeBytes)
            {
                problems.Add($"Tệp \"{name}\" vượt quá {AttachmentRules.MaxFileSizeBytes / (1024 * 1024)} MB.");
            }
            else if (!AttachmentRules.AllowedExtensions.Contains(Path.GetExtension(name).ToLowerInvariant()))
            {
                problems.Add($"Tệp \"{name}\" không đúng định dạng (chấp nhận: {AttachmentRules.AllowedExtensionsText}).");
            }
        }

        return [.. problems];
    }

    private void DeleteFiles(IEnumerable<StoredAttachment> files)
    {
        foreach (var file in files)
        {
            try
            {
                storage.Delete(file.StoragePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Không thể xóa tệp chứng từ tạm {StoragePath} khi rollback.", file.StoragePath);
            }
        }
    }

    private static DateTimeOffset ToUtcMidnight(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static DateTimeOffset ToUtcMidnight(DateTimeOffset value) =>
        new(value.UtcDateTime.Date, TimeSpan.Zero);

    private static string FormatDate(DateTimeOffset value) =>
        value.UtcDateTime.ToString(ProductionVolumeRules.DateFormat, CultureInfo.InvariantCulture);
}
