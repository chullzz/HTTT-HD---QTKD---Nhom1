using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Billing;

/// <summary>
/// UC-45 (PB-47): ghi một Khoản thanh toán của khách hàng. Khoản thanh toán, số đã thu, số còn nợ, trạng thái
/// và Nhật ký thao tác lưu trong cùng một transaction, sau khi đã khóa dòng Công nợ.
/// </summary>
public sealed class ReceivablePaymentService(
    AppDbContext db,
    ICurrentUser user,
    TimeProvider clock,
    IAttachmentStorage storage,
    ILogger<ReceivablePaymentService> logger)
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string InvalidTitle = "Thông tin thanh toán chưa hợp lệ.";
    private const int MaxDocumentNumberLength = 100;
    private const int MaxNoteLength = 1000;

    public async Task<RecordReceivablePaymentResult> RecordAsync(
        Guid receivableId,
        RecordReceivablePaymentRequest request,
        Guid idempotencyKey,
        string? ipAddress,
        CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var files = request.Files ?? [];
        var errors = new Dictionary<string, string[]>();
        var input = Validate(request, files, now, errors);
        if (errors.Count > 0) return Invalid(errors);

        var requestHash = await HashAsync(input, files, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Khóa dòng trước khi đọc để hai lần ghi đồng thời không cùng dựa trên một số còn nợ, và khóa trùng luôn được thấy.
        foreach (var entry in db.ChangeTracker.Entries<Receivable>().Where(e => e.Entity.Id == receivableId).ToList())
        {
            entry.State = EntityState.Detached;
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM receivables WHERE id = {receivableId} FOR UPDATE", ct);
        var receivable = await db.Set<Receivable>().SingleOrDefaultAsync(r => r.Id == receivableId, ct);
        if (receivable is null) return new(StatusCodes.Status404NotFound, ErrorTitle: "Không tìm thấy khoản Công nợ.");

        var existing = ReceivablePaymentRecord.ListFromJson(receivable.PaymentRecords)
            .Find(r => r.IdempotencyKey == idempotencyKey);
        if (existing is not null)
        {
            return existing.RequestHash == requestHash
                ? new(StatusCodes.Status200OK, ToData(existing, receivable, now))
                : new(StatusCodes.Status409Conflict,
                    ErrorTitle: "Lần gửi này đã được ghi nhận với nội dung khác. Vui lòng tải lại khoản Công nợ để kiểm tra.");
        }

        if (input.Amount > receivable.RemainingAmount)
        {
            errors["amount"] = [receivable.RemainingAmount > 0
                ? $"Số tiền vượt số còn nợ {receivable.RemainingAmount.ToString("#,##0.##", CultureInfo.GetCultureInfo("vi-VN"))} VND."
                : "Khoản Công nợ đã thanh toán đủ, không còn nợ."];
            return Invalid(errors) with { RemainingAmount = receivable.RemainingAmount };
        }

        var attachments = new List<StoredAttachment>();
        var commitAttempted = false;
        try
        {
            foreach (var file in files) attachments.Add(await SaveFileAsync(file, now, ct));

            var record = new ReceivablePaymentRecord(
                ReceivableStatuses.ToStoredDueDate(input.PaidOn),
                input.Amount,
                input.Method,
                input.Note,
                Guid.NewGuid(),
                input.DocumentNumber,
                attachments,
                user.Id,
                now,
                idempotencyKey,
                requestHash);
            await ApplyAsync(receivable, record, ipAddress, now, ct);

            await db.SaveChangesAsync(ct);
            commitAttempted = true;
            await transaction.CommitAsync(ct);
            return new(StatusCodes.Status201Created, ToData(record, receivable, now));
        }
        catch (Exception ex)
        {
            if (commitAttempted)
            {
                // PostgreSQL có thể đã commit dù kết nối đứt trước khi nhận xác nhận, khi đó khoản thanh toán đang dùng các tệp này.
                logger.LogWarning("Chưa rõ kết quả commit khi ghi nhận thanh toán cho Công nợ {ReceivableId}; giữ {FileCount} tệp chứng từ.",
                    receivableId, attachments.Count);
            }
            else
            {
                attachments.ForEach(DeleteFile);
            }

            if (ex is OperationCanceledException) throw;

            logger.LogError(ex, "Ghi nhận thanh toán cho Công nợ {ReceivableId} thất bại.", receivableId);
            return new(StatusCodes.Status500InternalServerError, ErrorTitle: commitAttempted
                ? "Chưa xác nhận được kết quả do mất kết nối. Hãy bấm Lưu lại, hệ thống không ghi trùng khoản này."
                : "Chưa ghi nhận được khoản thanh toán. Vui lòng thử lại.");
        }
    }

    /// <summary>Tệp chứng từ của một khoản thanh toán; <c>null</c> nếu không thuộc khoản Công nợ này hoặc không còn tệp.</summary>
    public async Task<(Stream Content, StoredAttachment File)?> OpenAttachmentAsync(Guid receivableId, Guid attachmentId, CancellationToken ct)
    {
        var json = await db.Set<Receivable>().AsNoTracking()
            .Where(r => r.Id == receivableId)
            .Select(r => r.PaymentRecords)
            .SingleOrDefaultAsync(ct);
        if (json is null) return null;

        var file = ReceivablePaymentRecord.ListFromJson(json)
            .SelectMany(r => r.Attachments ?? [])
            .FirstOrDefault(a => a.Id == attachmentId);
        return file is not null && storage.OpenRead(file.StoragePath) is { } content ? (content, file) : null;
    }

    private async Task ApplyAsync(
        Receivable receivable, ReceivablePaymentRecord record, string? ipAddress, DateTimeOffset now, CancellationToken ct)
    {
        var (statusBefore, paidBefore, remainingBefore) = (receivable.Status, receivable.PaidAmount, receivable.RemainingAmount);

        // Nối thêm vào mảng thay vì ghi lại cả danh sách để các khoản cũ giữ nguyên từng trường.
        var records = JsonNode.Parse(receivable.PaymentRecords)!.AsArray();
        records.Add(JsonSerializer.SerializeToNode(record, JsonSerializerOptions.Web));
        receivable.PaymentRecords = records.ToJsonString();
        receivable.PaidAmount += record.Amount;
        receivable.RemainingAmount -= record.Amount;
        receivable.Status = receivable.RemainingAmount == 0 ? ReceivableStatuses.Settled : ReceivableStatuses.PartiallyPaid;
        receivable.UpdatedAt = now;

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Action = "RecordCustomerPayment",
            EntityType = nameof(Receivable),
            EntityId = receivable.Id,
            EntityCode = await db.Set<PaymentSheet>().Where(s => s.Id == receivable.PaymentSheetId).Select(s => s.Code).SingleAsync(ct),
            StatusBefore = statusBefore,
            StatusAfter = receivable.Status,
            ChangesJson = JsonSerializer.Serialize(new
            {
                paymentId = record.Id,
                amount = record.Amount,
                paidAt = ReceivableStatuses.ToDueDay(record.PaidAt).ToString(DateFormat, CultureInfo.InvariantCulture),
                method = record.Method,
                documentNumber = record.DocumentNumber,
                attachments = record.Attachments!.Select(a => a.FileName),
                paidAmount = new { before = paidBefore, after = receivable.PaidAmount },
                remainingAmount = new { before = remainingBefore, after = receivable.RemainingAmount },
            }),
            Note = record.Note,
            IpAddress = ipAddress,
            CreatedAt = now,
        });
    }

    private sealed record PaymentInput(decimal Amount, DateOnly PaidOn, string Method, string DocumentNumber, string? Note);

    private static PaymentInput Validate(
        RecordReceivablePaymentRequest request, List<IFormFile> files, DateTimeOffset now, Dictionary<string, string[]> errors)
    {
        if (ValidateAmount(request.Amount, out var amount) is { } amountError) errors["amount"] = [amountError];
        if (ValidatePaidAt(request.PaidAt, now, out var paidOn) is { } paidAtError) errors["paidAt"] = [paidAtError];

        var method = request.Method?.Trim() ?? "";
        if (method.Length == 0) errors["method"] = ["Vui lòng chọn phương thức thanh toán."];
        else if (!ReceivablePaymentMethods.All.Contains(method)) errors["method"] = ["Phương thức thanh toán không hợp lệ."];

        var documentNumber = request.DocumentNumber?.Trim() ?? "";
        if (documentNumber.Length == 0) errors["documentNumber"] = ["Vui lòng nhập số chứng từ."];
        else if (documentNumber.Length > MaxDocumentNumberLength) errors["documentNumber"] = [$"Số chứng từ tối đa {MaxDocumentNumberLength} ký tự."];

        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        if (note?.Length > MaxNoteLength) errors["note"] = [$"Ghi chú tối đa {MaxNoteLength} ký tự."];

        ReceivableAttachmentValidator.ValidateFiles(files, errors);
        return new(amount, paidOn, method, documentNumber, note);
    }

    private static string? ValidateAmount(string? text, out decimal amount)
    {
        amount = 0;
        if (string.IsNullOrWhiteSpace(text)) return "Vui lòng nhập số tiền.";
        // Không nhận dấu phân cách hàng nghìn: "1.500.000" hay "1,500" phải báo lỗi thay vì bị hiểu thành số khác.
        if (!decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out amount))
        {
            return "Số tiền không hợp lệ.";
        }

        if (amount <= 0) return "Số tiền phải lớn hơn 0.";
        return amount.Scale > 2 ? "Số tiền tối đa 2 chữ số thập phân." : null;
    }

    private static string? ValidatePaidAt(string? text, DateTimeOffset now, out DateOnly day)
    {
        day = default;
        if (string.IsNullOrWhiteSpace(text)) return "Vui lòng nhập ngày thanh toán.";
        if (!DateOnly.TryParseExact(text.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            return "Ngày thanh toán không đúng định dạng ngày.";
        }

        return day > ReceivableStatuses.TodayInVietnam(now) ? "Ngày thanh toán không được ở tương lai." : null;
    }

    private static async Task<string> HashAsync(PaymentInput input, List<IFormFile> files, CancellationToken ct) =>
        ReceivableAttachmentValidator.ComputeSha256(JsonSerializer.Serialize(new
        {
            amount = input.Amount.ToString("0.00", CultureInfo.InvariantCulture),
            input.PaidOn,
            input.Method,
            input.DocumentNumber,
            input.Note,
            files = await ReceivableAttachmentValidator.ComputeFilesFingerprintAsync(files, ct),
        }));

    /// <summary>Phạm vi Customer: Khách hàng xem được chứng từ thanh toán của mình ở Cổng khách hàng (UC-62).</summary>
    private async Task<StoredAttachment> SaveFileAsync(IFormFile file, DateTimeOffset now, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        var stored = await storage.SaveAsync(id, file, ct);
        return new(
            id,
            AttachmentRules.SafeFileName(file.FileName),
            string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
            stored.SizeBytes,
            stored.ChecksumSha256,
            stored.StoragePath,
            user.Id,
            now,
            AttachmentVisibilities.Customer);
    }

    /// <summary>Lỗi dọn tệp không được che mất lỗi gốc.</summary>
    private void DeleteFile(StoredAttachment file)
    {
        try
        {
            storage.Delete(file.StoragePath);
        }
        catch (Exception cleanupError)
        {
            logger.LogWarning(cleanupError, "Không xóa được tệp chứng từ {StoragePath}.", file.StoragePath);
        }
    }

    private static RecordedReceivablePayment ToData(ReceivablePaymentRecord record, Receivable receivable, DateTimeOffset now) =>
        new(ReceivablePaymentReceipt.From(record), PaymentSheetReceivable.From(receivable, now));

    private static RecordReceivablePaymentResult Invalid(IReadOnlyDictionary<string, string[]> errors) =>
        new(StatusCodes.Status400BadRequest, ErrorTitle: InvalidTitle, Errors: errors);
}
