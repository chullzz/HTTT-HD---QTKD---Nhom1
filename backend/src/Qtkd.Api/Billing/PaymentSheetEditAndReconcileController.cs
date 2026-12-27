using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Billing;

public sealed class ReconcileManualFormRequest
{
    public string? Outcome { get; set; }
    public string? Note { get; set; }
    public int ExpectedVersion { get; set; }
    public List<IFormFile>? Files { get; set; }
}

/// <summary>
/// UC-39, UC-40, PB-41, PB-42, TASK-90: Chỉnh sửa bảng thanh toán trước khi trình duyệt,
/// xuất PDF/Excel, gửi đối soát và ghi nhận kết quả đối soát thủ công từ Khách hàng.
/// </summary>
[ApiController]
[Route("api/v1/payment-sheets")]
public sealed class PaymentSheetEditAndReconcileController(
    AppDbContext db,
    ICurrentUser user,
    IAttachmentStorage storage,
    TimeProvider clock,
    PaymentSheetOperations operations,
    ILogger<PaymentSheetEditAndReconcileController> logger) : ControllerBase
{
    private const int MaxReasonLength = 500;
    private const int MaxNoteLength = 1000;
    private const long MaxRequestBytes = (AttachmentRules.MaxFilesPerUpload * AttachmentRules.MaxFileSizeBytes) + (1024 * 1024);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly string[] EditableStatuses =
    [
        "Draft",
        "RevisionRequested",
        "CustomerDisputed",
    ];

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> Edit(Guid id, [FromBody] EditPaymentSheetRequest request, CancellationToken ct)
    {
        var reason = request.EditReason?.Trim() ?? string.Empty;
        var inputErrors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(reason))
        {
            inputErrors["editReason"] = ["Vui lòng nhập lý do chỉnh sửa bảng thanh toán."];
        }
        else if (reason.Length > MaxReasonLength)
        {
            inputErrors["editReason"] = [$"Lý do chỉnh sửa tối đa {MaxReasonLength} ký tự."];
        }

        if (request.Lines is null || request.Lines.Count == 0)
        {
            inputErrors["lines"] = ["Danh sách dòng dịch vụ không được rỗng."];
        }
        else if (request.Lines.Select(l => l.LineId).Distinct().Count() != request.Lines.Count)
        {
            inputErrors["lines"] = ["Danh sách dòng dịch vụ không được chứa dòng trùng lặp."];
        }
        else
        {
            foreach (var line in request.Lines)
            {
                if (line.Quantity <= 0m)
                {
                    inputErrors["lines"] = ["Số lượng từng dòng phải lớn hơn 0."];
                    break;
                }

                if (line.UnitPrice < 0m)
                {
                    inputErrors["lines"] = ["Đơn giá từng dòng không được âm."];
                    break;
                }
            }
        }

        if (inputErrors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(inputErrors)
            {
                Title = "Thông tin chỉnh sửa bảng thanh toán không hợp lệ",
            });
        }

        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM payment_sheets WHERE id = {id} FOR UPDATE",
            ct);

        var sheet = await db.Set<PaymentSheet>().SingleOrDefaultAsync(s => s.Id == id, ct);
        if (sheet is null)
        {
            await transaction.RollbackAsync(ct);
            return NotFound(new { title = "Không tìm thấy bảng thanh toán." });
        }

        if (sheet.CreatedBy != user.Id)
        {
            await transaction.RollbackAsync(ct);
            return Forbid();
        }

        if (sheet.IsAdjustment)
        {
            await transaction.RollbackAsync(ct);
            return Conflict(new { title = "Hồ sơ điều chỉnh / hủy không hỗ trợ chỉnh sửa tay số lượng hoặc đơn giá." });
        }

        if (!EditableStatuses.Contains(sheet.Status, StringComparer.Ordinal))
        {
            await transaction.RollbackAsync(ct);
            var message = sheet.Status is "Approved" or "SigningComplete"
                ? "Bảng thanh toán đã được duyệt hoặc ký hoàn tất, không thể sửa trực tiếp; vui lòng lập hồ sơ điều chỉnh hoặc hủy."
                : "Bảng thanh toán ở trạng thái hiện tại không cho phép chỉnh sửa trực tiếp.";
            return Conflict(new { title = message });
        }

        if (sheet.Version != request.ExpectedVersion)
        {
            await transaction.RollbackAsync(ct);
            return Conflict(new { title = "Dữ liệu bảng thanh toán vừa được cập nhật. Vui lòng tải lại trước khi lưu." });
        }

        var existingLines = await db.Set<PaymentSheetLine>()
            .Where(l => l.PaymentSheetId == id)
            .ToListAsync(ct);

        var inputById = request.Lines!.ToDictionary(l => l.LineId);
        if (inputById.Count != existingLines.Count || existingLines.Any(l => !inputById.ContainsKey(l.Id)))
        {
            await transaction.RollbackAsync(ct);
            return BadRequest(new { title = "Danh sách dòng dịch vụ không khớp với bảng thanh toán hiện tại." });
        }

        var statusBefore = sheet.Status;
        var beforeSubtotal = sheet.Subtotal;
        var beforeTotalTax = sheet.TotalTax;
        var beforeGrandTotal = sheet.GrandTotal;
        var changedLinesLog = new List<object>();

        decimal newSubtotal = 0m;
        decimal newTotalTax = 0m;

        foreach (var line in existingLines)
        {
            var input = inputById[line.Id];
            var lineTotal = Math.Round(input.Quantity * input.UnitPrice, 2, MidpointRounding.AwayFromZero);
            var taxAmount = Math.Round(lineTotal * line.TaxRate, 2, MidpointRounding.AwayFromZero);

            if (line.Quantity != input.Quantity || line.UnitPrice != input.UnitPrice)
            {
                changedLinesLog.Add(new
                {
                    lineId = line.Id,
                    serviceId = line.ServiceId,
                    before = new { quantity = line.Quantity, unitPrice = line.UnitPrice, lineTotal = line.LineTotal, taxAmount = line.TaxAmount },
                    after = new { quantity = input.Quantity, unitPrice = input.UnitPrice, lineTotal, taxAmount },
                });

                if (line.Quantity != input.Quantity)
                {
                    line.PreviousQuantity = line.Quantity;
                    line.Quantity = input.Quantity;
                }

                if (line.UnitPrice != input.UnitPrice)
                {
                    line.PreviousUnitPrice = line.UnitPrice;
                    line.UnitPrice = input.UnitPrice;
                }

                line.LineTotal = lineTotal;
                line.TaxAmount = taxAmount;
            }

            newSubtotal += line.LineTotal;
            newTotalTax += line.TaxAmount;
        }

        var newGrandTotal = newSubtotal + newTotalTax;
        if (newSubtotal < 0m || newGrandTotal < 0m)
        {
            await transaction.RollbackAsync(ct);
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["grandTotal"] = ["Tổng tiền thanh toán không được âm."],
            })
            {
                Title = "Tổng tiền thanh toán không hợp lệ",
            });
        }

        if (changedLinesLog.Count == 0)
        {
            await transaction.RollbackAsync(ct);
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["lines"] = ["Chưa có thay đổi nào về số lượng hoặc đơn giá."],
            })
            {
                Title = "Chưa có thay đổi để lưu",
            });
        }

        sheet.Subtotal = newSubtotal;
        sheet.TotalTax = newTotalTax;
        sheet.GrandTotal = newGrandTotal;
        sheet.EditReason = reason;
        sheet.Status = "Draft";
        if (string.Equals(sheet.ReconciliationStatus, ReconciliationStatuses.Disputed, StringComparison.Ordinal))
        {
            sheet.ReconciliationStatus = ReconciliationStatuses.PendingReReconciliation;
        }

        sheet.Version++;
        sheet.UpdatedAt = now;

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            EntityType = nameof(PaymentSheet),
            EntityId = sheet.Id,
            EntityCode = sheet.Code,
            Action = "EditPaymentSheet",
            StatusBefore = statusBefore,
            StatusAfter = sheet.Status,
            Note = reason,
            ChangesJson = JsonSerializer.Serialize(new
            {
                before = new { subtotal = beforeSubtotal, totalTax = beforeTotalTax, grandTotal = beforeGrandTotal },
                after = new { subtotal = newSubtotal, totalTax = newTotalTax, grandTotal = newGrandTotal },
                lines = changedLinesLog,
            }, JsonOptions),
            CreatedAt = now,
        });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return Ok(await operations.DetailAsync(sheet.Id, ct));
    }

    [HttpGet("{id:guid}/export")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> Export(Guid id, [FromQuery] string format = "pdf", CancellationToken ct = default)
    {
        var normalizedFormat = format?.Trim().ToLowerInvariant();
        if (normalizedFormat is not ("pdf" or "xlsx"))
        {
            return BadRequest(new { title = "Định dạng xuất phải là pdf hoặc xlsx." });
        }

        var detail = await operations.DetailAsync(id, ct);
        if (detail is null)
        {
            return NotFound(new { title = "Không tìm thấy bảng thanh toán." });
        }

        if (detail.CreatedBy != user.Id)
        {
            return Forbid();
        }

        var now = clock.GetUtcNow();
        if (normalizedFormat == "pdf")
        {
            var pdfBytes = PaymentSheetPdf.Render(detail, now);
            return File(pdfBytes, "application/pdf", $"{detail.Code}.pdf");
        }

        var excelBytes = PaymentSheetExcel.Render(detail, now);
        return File(
            excelBytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"{detail.Code}.xlsx");
    }

    /// <summary>Tải tệp minh chứng trong phản hồi báo sai của Khách hàng (UC-40 A9, UC-54).</summary>
    [HttpGet("{id:guid}/customer-feedback-attachments/{attachmentId:guid}")]
    [RequirePermission(Permissions.SettlementView)]
    public async Task<IActionResult> DownloadCustomerFeedbackAttachment(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var attachment = await operations.FindCustomerFeedbackAttachmentAsync(id, attachmentId, ct);
        var stream = attachment is null ? null : storage.OpenRead(attachment.StoragePath);
        return attachment is null || stream is null
            ? NotFound(new { title = "Tệp minh chứng không còn khả dụng." })
            : File(stream, attachment.ContentType, attachment.FileName);
    }

    [HttpPost("{id:guid}/send-reconciliation")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> SendReconciliation(
        Guid id,
        [FromBody] SendReconciliationRequest request,
        CancellationToken ct)
    {
        var normalizedFormat = request.Format?.Trim().ToLowerInvariant();
        if (normalizedFormat is not ("pdf" or "xlsx"))
        {
            return BadRequest(new { title = "Định dạng gửi đối soát phải là pdf hoặc xlsx." });
        }

        var note = request.Note?.Trim();
        if (!string.IsNullOrEmpty(note) && note.Length > MaxNoteLength)
        {
            return BadRequest(new { title = $"Ghi chú tối đa {MaxNoteLength} ký tự." });
        }

        var detail = await operations.DetailAsync(id, ct);
        if (detail is null)
        {
            return NotFound(new { title = "Không tìm thấy bảng thanh toán." });
        }

        if (detail.CreatedBy != user.Id)
        {
            return Forbid();
        }

        var now = clock.GetUtcNow();
        var fileId = Guid.NewGuid();
        var fileName = normalizedFormat == "pdf" ? $"{detail.Code}-doi-soat.pdf" : $"{detail.Code}-doi-soat.xlsx";
        var contentType = normalizedFormat == "pdf"
            ? "application/pdf"
            : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        byte[] renderedBytes;
        try
        {
            renderedBytes = normalizedFormat == "pdf"
                ? PaymentSheetPdf.Render(detail, now)
                : PaymentSheetExcel.Render(detail, now);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Không thể kết xuất tệp đối soát cho bảng thanh toán {PaymentSheetId}.", id);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                title = "Không thể kết xuất tệp đối soát lúc này. Vui lòng thử lại.",
            });
        }

        await using var stream = new MemoryStream(renderedBytes);
        var formFile = new FormFile(stream, 0, renderedBytes.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType,
        };
        var stored = await storage.SaveAsync(fileId, formFile, ct);
        var newAttachment = new StoredAttachment(
            Id: fileId,
            FileName: fileName,
            ContentType: contentType,
            SizeBytes: stored.SizeBytes,
            ChecksumSha256: stored.ChecksumSha256,
            StoragePath: stored.StoragePath,
            UploadedById: user.Id,
            UploadedAt: now,
            Visibility: "Customer");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM payment_sheets WHERE id = {id} FOR UPDATE",
                ct);

            var sheet = await db.Set<PaymentSheet>().SingleOrDefaultAsync(s => s.Id == id, ct);
            if (sheet is null)
            {
                await transaction.RollbackAsync(ct);
                TryDeleteFile(stored.StoragePath);
                return NotFound(new { title = "Không tìm thấy bảng thanh toán." });
            }

            if (sheet.CreatedBy != user.Id)
            {
                await transaction.RollbackAsync(ct);
                TryDeleteFile(stored.StoragePath);
                return Forbid();
            }

            if (!EditableStatuses.Contains(sheet.Status, StringComparer.Ordinal))
            {
                await transaction.RollbackAsync(ct);
                TryDeleteFile(stored.StoragePath);
                return Conflict(new { title = "Chỉ gửi đối soát khi bảng thanh toán ở trạng thái Nháp, Yêu cầu sửa hoặc Khách hàng báo sai." });
            }

            if (sheet.Version != request.ExpectedVersion)
            {
                await transaction.RollbackAsync(ct);
                TryDeleteFile(stored.StoragePath);
                return Conflict(new { title = "Dữ liệu bảng thanh toán vừa thay đổi. Vui lòng tải lại trước khi gửi đối soát." });
            }

            if (await PaymentSheetValidation.IsPeriodPendingReReconciliationAsync(db, sheet.PeriodId, ct))
            {
                await transaction.RollbackAsync(ct);
                TryDeleteFile(stored.StoragePath);
                return Conflict(new { title = "Kỳ sản lượng đang chờ đối soát lại. Không thể gửi đối soát bảng thanh toán." });
            }

            var lines = await db.Set<PaymentSheetLine>().AsNoTracking()
                .Where(l => l.PaymentSheetId == sheet.Id)
                .ToListAsync(ct);
            var pay04 = await PaymentSheetValidation.ValidatePay04Async(db, sheet, lines, ct);
            if (!pay04.IsValid)
            {
                await transaction.RollbackAsync(ct);
                TryDeleteFile(stored.StoragePath);
                return BadRequest(new { title = pay04.ErrorMessage });
            }

            var statusBefore = sheet.Status;
            var attachments = StoredAttachments.FromJson(sheet.Attachments).ToList();
            attachments.Add(newAttachment);

            sheet.Attachments = StoredAttachments.ToJson(attachments);
            sheet.Status = "WaitingCustomer";
            sheet.ReconciliationStatus = ReconciliationStatuses.PendingCustomerReconciliation;
            sheet.Version++;
            sheet.UpdatedAt = now;

            var customerAccountIds = await db.Set<CustomerAccount>().AsNoTracking()
                .Where(ca => ca.CustomerId == sheet.CustomerId && ca.Status == CustomerAccountStatuses.Active)
                .Select(ca => ca.Id)
                .ToListAsync(ct);

            foreach (var accountId in customerAccountIds)
            {
                db.Add(new Notification
                {
                    Id = Guid.NewGuid(),
                    RecipientCustomerAccountId = accountId,
                    Title = $"Bảng thanh toán {sheet.Code} chờ đối soát",
                    Message = string.IsNullOrEmpty(note)
                        ? $"Bảng thanh toán {sheet.Code} đã được gửi để Quý khách đối soát."
                        : $"Bảng thanh toán {sheet.Code} đã được gửi để Quý khách đối soát. Ghi chú: {note}",
                    NotificationType = "PaymentSheetReconciliationSent",
                    RelatedEntityType = nameof(PaymentSheet),
                    RelatedEntityId = sheet.Id,
                    CreatedAt = now,
                });
            }

            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                EntityType = nameof(PaymentSheet),
                EntityId = sheet.Id,
                EntityCode = sheet.Code,
                Action = "SendPaymentSheetReconciliation",
                StatusBefore = statusBefore,
                StatusAfter = sheet.Status,
                Note = note,
                ChangesJson = JsonSerializer.Serialize(new { format = normalizedFormat, fileName }, JsonOptions),
                CreatedAt = now,
            });

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return Ok(await operations.DetailAsync(sheet.Id, ct));
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            TryDeleteFile(stored.StoragePath);
            throw;
        }
    }

    [HttpPost("{id:guid}/reconcile-manual")]
    [RequirePermission(Permissions.SettlementCreate)]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<IActionResult> ReconcileManual(
        Guid id,
        [FromForm] ReconcileManualFormRequest request,
        CancellationToken ct)
    {
        var outcome = request.Outcome?.Trim();
        var isAgreed = string.Equals(outcome, "Agreed", StringComparison.OrdinalIgnoreCase);
        var isDisputed = string.Equals(outcome, "Disputed", StringComparison.OrdinalIgnoreCase);
        if (!isAgreed && !isDisputed)
        {
            return BadRequest(new { title = "Kết quả đối soát phải là Agreed hoặc Disputed." });
        }

        var note = request.Note?.Trim();
        if (isDisputed && string.IsNullOrWhiteSpace(note))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["note"] = ["Vui lòng nhập nội dung báo sai của khách hàng."],
            })
            {
                Title = "Thiếu nội dung báo sai",
            });
        }

        if (!string.IsNullOrEmpty(note) && note.Length > MaxNoteLength)
        {
            return BadRequest(new { title = $"Ghi chú tối đa {MaxNoteLength} ký tự." });
        }

        var uploadedFiles = request.Files ?? [];
        if (uploadedFiles.Count > 0)
        {
            var fileProblems = ValidateUploadedFiles(uploadedFiles);
            if (fileProblems.Length > 0)
            {
                return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
                {
                    ["files"] = fileProblems,
                }));
            }
        }

        var now = clock.GetUtcNow();
        var savedAttachments = new List<StoredAttachment>();
        foreach (var file in uploadedFiles)
        {
            var fileId = Guid.NewGuid();
            var stored = await storage.SaveAsync(fileId, file, ct);
            savedAttachments.Add(new StoredAttachment(
                Id: fileId,
                FileName: AttachmentRules.SafeFileName(file.FileName),
                ContentType: string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
                SizeBytes: stored.SizeBytes,
                ChecksumSha256: stored.ChecksumSha256,
                StoragePath: stored.StoragePath,
                UploadedById: user.Id,
                UploadedAt: now,
                Visibility: "Internal"));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM payment_sheets WHERE id = {id} FOR UPDATE",
                ct);

            var sheet = await db.Set<PaymentSheet>().SingleOrDefaultAsync(s => s.Id == id, ct);
            if (sheet is null)
            {
                await transaction.RollbackAsync(ct);
                DeleteFiles(savedAttachments);
                return NotFound(new { title = "Không tìm thấy bảng thanh toán." });
            }

            if (sheet.CreatedBy != user.Id)
            {
                await transaction.RollbackAsync(ct);
                DeleteFiles(savedAttachments);
                return Forbid();
            }

            if (!string.Equals(sheet.Status, "WaitingCustomer", StringComparison.Ordinal))
            {
                await transaction.RollbackAsync(ct);
                DeleteFiles(savedAttachments);
                return Conflict(new { title = "Chỉ ghi nhận kết quả đối soát khi bảng thanh toán đang ở trạng thái Chờ khách hàng." });
            }

            if (sheet.Version != request.ExpectedVersion)
            {
                await transaction.RollbackAsync(ct);
                DeleteFiles(savedAttachments);
                return Conflict(new { title = "Dữ liệu bảng thanh toán vừa thay đổi. Vui lòng tải lại trước khi ghi nhận." });
            }

            var statusBefore = sheet.Status;
            if (savedAttachments.Count > 0)
            {
                var attachments = StoredAttachments.FromJson(sheet.Attachments).ToList();
                attachments.AddRange(savedAttachments);
                sheet.Attachments = StoredAttachments.ToJson(attachments);
            }

            sheet.Status = isAgreed ? PaymentSheetApprovalHandler.CustomerAgreedStatus : "CustomerDisputed";
            sheet.ReconciliationStatus = isAgreed ? ReconciliationStatuses.Agreed : ReconciliationStatuses.Disputed;
            sheet.Version++;
            sheet.UpdatedAt = now;

            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                EntityType = nameof(PaymentSheet),
                EntityId = sheet.Id,
                EntityCode = sheet.Code,
                Action = isAgreed ? "ReconcilePaymentSheetAgreed" : "ReconcilePaymentSheetDisputed",
                StatusBefore = statusBefore,
                StatusAfter = sheet.Status,
                Note = note,
                ChangesJson = JsonSerializer.Serialize(new
                {
                    outcome = isAgreed ? "Agreed" : "Disputed",
                    reconciliationStatus = sheet.ReconciliationStatus,
                    attachmentCount = savedAttachments.Count,
                }, JsonOptions),
                CreatedAt = now,
            });

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return Ok(await operations.DetailAsync(sheet.Id, ct));
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            DeleteFiles(savedAttachments);
            throw;
        }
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
            TryDeleteFile(file.StoragePath);
        }
    }

    private void TryDeleteFile(string storagePath)
    {
        try
        {
            storage.Delete(storagePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Không thể xóa tệp tạm {StoragePath} khi rollback.", storagePath);
        }
    }
}
