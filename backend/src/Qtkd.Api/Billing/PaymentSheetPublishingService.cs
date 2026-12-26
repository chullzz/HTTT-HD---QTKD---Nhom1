using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Billing;

public sealed record PaymentSheetPublishingResult(
    int StatusCode,
    string? ErrorTitle = null,
    string? DueDateError = null,
    string? CurrentStatus = null,
    OpenPaymentSheetAdjustment? OpenAdjustment = null,
    PaymentSheetReceivable? Receivable = null);

/// <summary>
/// UC-42 (PB-44): phát hành Bảng thanh toán đã Ký hoàn tất. Bản PDF đã ký, Công nợ, trạng thái Đã phát hành
/// và Nhật ký thao tác lưu trong cùng một transaction.
/// </summary>
public sealed class PaymentSheetPublishingService(
    AppDbContext db,
    ICurrentUser user,
    TimeProvider clock,
    IAttachmentStorage storage,
    PaymentSheetSigningDocumentHandler sheets,
    PaymentSheetAdjustments adjustments,
    ILogger<PaymentSheetPublishingService> logger)
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string PdfContentType = "application/pdf";

    public async Task<PaymentSheetPublishingResult> PublishAsync(Guid id, string? dueDate, string? ipAddress, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Khóa dòng trước khi đọc trạng thái để hai lần phát hành, hoặc phát hành và lập hồ sơ điều chỉnh, không chạy chen nhau.
        await sheets.LockDocumentAsync(id, ct);
        var sheet = await db.Set<PaymentSheet>().SingleOrDefaultAsync(s => s.Id == id, ct);
        if (sheet is null) return new(StatusCodes.Status404NotFound, "Không tìm thấy Bảng thanh toán.");
        if (await FindBlockAsync(sheet, now, ct) is { } blocked) return blocked;
        if (ValidateDueDate(dueDate, now, out var dueDay) is { } dueDateError)
        {
            return new(StatusCodes.Status400BadRequest, "Hạn thanh toán chưa hợp lệ.", DueDateError: dueDateError);
        }

        using var pdf = await ReadSignedPdfAsync(id, ct);
        if (pdf is null)
        {
            return Conflict("Chưa lấy được bản PDF đã ký nên chưa phát hành được. Vui lòng thử lại sau.", sheet.Status);
        }

        string? copyPath = null;
        var commitAttempted = false;
        try
        {
            var attachmentId = Guid.NewGuid();
            var fileName = $"{sheet.Code}-da-ky-dien-tu.pdf";
            var stored = await storage.SaveAsync(
                attachmentId,
                new FormFile(pdf, 0, pdf.Length, "file", fileName) { Headers = new HeaderDictionary(), ContentType = PdfContentType },
                ct);
            copyPath = stored.StoragePath;

            var receivable = new Receivable
            {
                Id = Guid.NewGuid(),
                PaymentSheetId = sheet.Id,
                CustomerId = sheet.CustomerId,
                TotalAmount = sheet.GrandTotal,
                PaidAmount = 0m,
                RemainingAmount = sheet.GrandTotal,
                DueDate = ReceivableStatuses.ToStoredDueDate(dueDay),
                Status = sheet.GrandTotal > 0 ? ReceivableStatuses.Outstanding : ReceivableStatuses.Settled,
                CreatedAt = now,
            };
            db.Add(receivable);

            // Internal: Cổng khách hàng đã hiển thị bản này từ Phiên ký, để Customer sẽ thành hai tệp trùng nhau.
            var attachment = new StoredAttachment(
                attachmentId, fileName, PdfContentType, stored.SizeBytes, stored.ChecksumSha256, stored.StoragePath,
                user.Id, now, AttachmentVisibilities.Internal);
            var previousStatus = sheet.Status;
            sheet.Attachments = StoredAttachments.ToJson([.. StoredAttachments.FromJson(sheet.Attachments), attachment]);
            sheet.Status = PaymentSheetSigningDocumentHandler.PublishedStatus;
            sheet.Version++;
            sheet.UpdatedAt = now;

            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Action = "PublishPaymentSheet",
                EntityType = nameof(PaymentSheet),
                EntityId = sheet.Id,
                EntityCode = sheet.Code,
                StatusBefore = previousStatus,
                StatusAfter = sheet.Status,
                ChangesJson = JsonSerializer.Serialize(new
                {
                    receivableId = receivable.Id,
                    totalAmount = receivable.TotalAmount,
                    dueDate = dueDay.ToString(DateFormat, CultureInfo.InvariantCulture),
                }),
                IpAddress = ipAddress,
                CreatedAt = now,
            });

            await db.SaveChangesAsync(ct);
            commitAttempted = true;
            await transaction.CommitAsync(ct);
            return new(StatusCodes.Status200OK);
        }
        catch (Exception ex)
        {
            if (commitAttempted)
            {
                // PostgreSQL có thể đã commit dù kết nối đứt trước khi nhận xác nhận, khi đó bảng đang dùng bản sao này.
                logger.LogWarning("Chưa rõ kết quả commit khi phát hành {PaymentSheetId}; giữ bản sao PDF {CopyPath} để kiểm tra.", id, copyPath);
            }
            else if (copyPath is not null)
            {
                DeleteCopy(copyPath);
            }

            if (ex is OperationCanceledException) throw;

            logger.LogError(ex, "Phát hành Bảng thanh toán {PaymentSheetId} thất bại.", id);
            return new(StatusCodes.Status500InternalServerError, commitAttempted
                ? "Chưa xác nhận được kết quả phát hành do mất kết nối. Vui lòng kiểm tra trạng thái Bảng thanh toán trước khi thử lại."
                : "Chưa phát hành được Bảng thanh toán, chưa có Công nợ nào được tạo. Vui lòng thử lại.");
        }
    }

    /// <summary>Chỉ xóa bản sao vừa lưu, không đụng tệp gốc ở EsignSession.PdfFilePath; lỗi dọn tệp không che mất lỗi gốc.</summary>
    private void DeleteCopy(string copyPath)
    {
        try
        {
            storage.Delete(copyPath);
        }
        catch (Exception cleanupError)
        {
            logger.LogWarning(cleanupError, "Không xóa được bản sao PDF {CopyPath}.", copyPath);
        }
    }

    /// <summary>Bản PDF đã ký đã lưu khi phát hành; <c>null</c> nếu bảng chưa phát hành hoặc không còn tệp.</summary>
    public async Task<(Stream Content, StoredAttachment File)?> OpenSignedPdfAsync(Guid id, CancellationToken ct)
    {
        var json = await db.Set<PaymentSheet>().AsNoTracking()
            .Where(s => s.Id == id && s.Status == PaymentSheetSigningDocumentHandler.PublishedStatus)
            .Select(s => s.Attachments)
            .SingleOrDefaultAsync(ct);
        if (json is null || await FindSignedSessionAsync(id, ct) is not { } session) return null;

        // Attachments còn chứa tệp đối soát (UC-40) nên nhận bản đã ký theo mã băm, không theo tên hay thứ tự.
        var file = StoredAttachments.FromJson(json).LastOrDefault(a => HashEquals(a.ChecksumSha256, session.PdfHash));
        return file is not null && storage.OpenRead(file.StoragePath) is { } content ? (content, file) : null;
    }

    private static string? ValidateDueDate(string? text, DateTimeOffset now, out DateOnly day)
    {
        day = default;
        if (string.IsNullOrWhiteSpace(text)) return "Vui lòng nhập hạn thanh toán.";
        if (!DateOnly.TryParseExact(text.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            return "Hạn thanh toán không đúng định dạng ngày.";
        }

        return day < ReceivableStatuses.TodayInVietnam(now) ? "Hạn thanh toán không được trước ngày phát hành." : null;
    }

    private async Task<PaymentSheetPublishingResult?> FindBlockAsync(PaymentSheet sheet, DateTimeOffset now, CancellationToken ct)
    {
        if (sheet.CreatedBy != user.Id)
        {
            return new(StatusCodes.Status403Forbidden, "Chỉ Người phụ trách Bảng thanh toán được phát hành.");
        }

        if (sheet.Status == PaymentSheetSigningDocumentHandler.PublishedStatus)
        {
            var existing = await db.Set<Receivable>().AsNoTracking().SingleOrDefaultAsync(r => r.PaymentSheetId == sheet.Id, ct);
            return Conflict("Bảng thanh toán đã được phát hành trước đó, không tạo thêm Công nợ.", sheet.Status) with
            {
                Receivable = existing is null ? null : PaymentSheetReceivable.From(existing, now),
            };
        }

        if (sheet.Status != PaymentSheetSigningDocumentHandler.SigningCompleteStatus)
        {
            return Conflict("Chỉ phát hành được Bảng thanh toán đã Ký hoàn tất.", sheet.Status);
        }

        if (sheet.AdjustmentKind == PaymentSheetAdjustmentKinds.Cancellation)
        {
            return Conflict("Bảng hủy không phát sinh Công nợ nên không phát hành.", sheet.Status);
        }

        return await adjustments.FindOpenAsync(sheet.Id, ct) is { } open
            ? Conflict($"Bảng thanh toán đang có hồ sơ điều chỉnh / hủy {open.Code} chưa xử lý xong nên chưa phát hành được.", sheet.Status) with
            {
                OpenAdjustment = open,
            }
            : null;
    }

    /// <summary>Đọc bản PDF cố định của Phiên ký thành công; <c>null</c> nếu thiếu phiên, thiếu tệp hoặc nội dung lệch mã băm.</summary>
    private async Task<MemoryStream?> ReadSignedPdfAsync(Guid id, CancellationToken ct)
    {
        if (await FindSignedSessionAsync(id, ct) is not { } session) return null;
        await using var source = storage.OpenRead(session.PdfFilePath);
        if (source is null) return null;

        var pdf = new MemoryStream();
        await source.CopyToAsync(pdf, ct);
        pdf.Position = 0;
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(pdf, ct));
        pdf.Position = 0;
        return HashEquals(hash, session.PdfHash) ? pdf : null;
    }

    private Task<EsignSession?> FindSignedSessionAsync(Guid id, CancellationToken ct) =>
        db.Set<EsignSession>().AsNoTracking()
            .Where(s => s.DocumentType == PaymentSheetSigningDocumentHandler.DocumentTypeCode
                && s.DocumentId == id
                && s.Status == EsignSessionStatuses.Signed)
            .OrderByDescending(s => s.CreatedAt)
            .ThenByDescending(s => s.Id)
            .FirstOrDefaultAsync(ct);

    private static bool HashEquals(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static PaymentSheetPublishingResult Conflict(string title, string currentStatus) =>
        new(StatusCodes.Status409Conflict, title, CurrentStatus: currentStatus);
}
