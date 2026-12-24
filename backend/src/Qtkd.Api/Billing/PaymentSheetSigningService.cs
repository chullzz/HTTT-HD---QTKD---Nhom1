using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;
using Qtkd.Api.System;

namespace Qtkd.Api.Billing;

public sealed record PaymentSheetSigningPreviewDto(
    Guid PaymentSheetId,
    string Code,
    string Name,
    string Status,
    int Version,
    bool CanSend,
    string? CannotSendReason,
    SigningPdfInfoDto Pdf,
    IReadOnlyList<SigningDirectorCandidateDto> DirectorCandidates,
    IReadOnlyList<SigningCustomerCandidateDto> CustomerCandidates,
    EsignSessionSummaryDto? ActiveSession,
    EsignSessionSummaryDto? LatestSession);

/// <summary>
/// UC-16, PAY-06: gửi Bảng thanh toán Đã duyệt đi ký, dùng chung phần tạo Phiên ký với Hợp đồng (ADR 0015).
/// Khác Hợp đồng: Bảng thanh toán chuyển sang Đang ký trong cùng transaction với Phiên ký.
/// </summary>
public sealed class PaymentSheetSigningService(
    AppDbContext db,
    ICurrentUser user,
    TimeProvider clock,
    IAttachmentStorage storage,
    PaymentSheetOperations operations,
    PaymentSheetSigningDocumentHandler handler,
    PaymentSheetAdjustments adjustments,
    ContractSigningService signing)
{
    private const string DocumentType = PaymentSheetSigningDocumentHandler.DocumentTypeCode;

    public async Task<SigningOperationResult<PaymentSheetSigningPreviewDto>> GetPreviewAsync(Guid id, CancellationToken ct)
    {
        var sheet = await db.Set<PaymentSheet>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct);
        if (sheet is null) return NotFound<PaymentSheetSigningPreviewDto>();

        var sessions = await db.Set<EsignSession>().AsNoTracking()
            .Where(s => s.DocumentType == DocumentType && s.DocumentId == id)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(ct);
        var active = sessions.FirstOrDefault(ContractSigningService.IsActiveSession);
        var latest = sessions.FirstOrDefault();

        var open = await adjustments.FindOpenAsync(id, ct);
        var reason = active is not null ? "Bảng thanh toán đang có phiên ký điện tử hoạt động."
            : sheet.Status != PaymentSheetSigningDocumentHandler.ApprovedStatus ? "Chỉ gửi ký điện tử được Bảng thanh toán ở trạng thái Đã duyệt."
            : !CanSend(sheet) ? ForbiddenMessage
            : open is not null ? OpenAdjustmentMessage(open)
            : null;

        return new(StatusCodes.Status200OK, Data: new PaymentSheetSigningPreviewDto(
            sheet.Id,
            sheet.Code,
            $"Bảng thanh toán {sheet.Code}",
            sheet.Status,
            sheet.Version,
            CanSend: reason is null,
            CannotSendReason: reason,
            Pdf: new SigningPdfInfoDto($"{sheet.Code}.pdf", 0, FromAttachment: false),
            DirectorCandidates: await signing.LoadDirectorCandidatesAsync(ct),
            CustomerCandidates: await signing.LoadCustomerCandidatesAsync(sheet.CustomerId, ct),
            ActiveSession: active is null ? null : ContractSigningService.ToSummary(active),
            LatestSession: latest is null ? null : ContractSigningService.ToSummary(latest)));
    }

    public async Task<SigningOperationResult<SendContractForSigningResultDto>> SendAsync(
        Guid id, SendContractForSigningInput input, string? idempotencyKey, string? ipAddress, CancellationToken ct)
    {
        var sheet = await db.Set<PaymentSheet>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct);
        if (sheet is null) return NotFound<SendContractForSigningResultDto>();
        if (!CanSend(sheet))
        {
            return new(StatusCodes.Status403Forbidden, ErrorCode: "signing.forbidden", ErrorMessage: ForbiddenMessage);
        }

        // Gửi lại cùng khóa phải nhận về phiên cũ dù Bảng thanh toán đã sang Đang ký.
        var key = idempotencyKey?.Trim();
        var isReplay = !string.IsNullOrEmpty(key) && await db.Set<EsignSession>().AnyAsync(
            s => s.DocumentType == DocumentType && s.DocumentId == id && s.IdempotencyKey == key, ct);
        if (!isReplay && await FindBlockAsync(sheet, input.ExpectedVersion, ct) is { } blocked) return blocked;

        return await signing.SendDocumentAsync(
            new SigningTarget(
                DocumentType,
                sheet.Id,
                sheet.Code,
                sheet.CustomerId,
                PreparePdf: token => PreparePdfAsync(sheet.Id, token),
                Lock: token => handler.LockDocumentAsync(sheet.Id, token),
                DispatchPendingMessage: "Đã lưu phiên ký và đưa vào hàng đợi gửi lại tự động.",
                OnCreating: (now, token) => MarkSigningAsync(sheet.Id, input.ExpectedVersion, now, ipAddress, token)),
            user.Id,
            ipAddress,
            idempotencyKey,
            input,
            ct);
    }

    private const string ForbiddenMessage = "Chỉ Người phụ trách Bảng thanh toán được gửi ký điện tử.";

    private bool CanSend(PaymentSheet sheet) => sheet.CreatedBy == user.Id && user.HasPermission(Permissions.SettlementCreate);

    /// <summary>Kiểm tra lại sau khi đã khóa dòng: trạng thái có thể đổi giữa lần đọc đầu và lúc tạo phiên.</summary>
    private async Task<SigningOperationResult<SendContractForSigningResultDto>?> MarkSigningAsync(
        Guid id, int expectedVersion, DateTimeOffset now, string? ipAddress, CancellationToken ct)
    {
        var sheet = await db.Set<PaymentSheet>().SingleAsync(s => s.Id == id, ct);
        if (await FindBlockAsync(sheet, expectedVersion, ct) is { } blocked) return blocked;

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Action = "SendPaymentSheetForSigning",
            EntityType = nameof(PaymentSheet),
            EntityId = sheet.Id,
            EntityCode = sheet.Code,
            StatusBefore = sheet.Status,
            StatusAfter = PaymentSheetSigningDocumentHandler.SigningStatus,
            IpAddress = ipAddress,
            CreatedAt = now,
        });
        sheet.Status = PaymentSheetSigningDocumentHandler.SigningStatus;
        sheet.Version++;
        sheet.UpdatedAt = now;
        return null;
    }

    private async Task<SigningOperationResult<SendContractForSigningResultDto>?> FindBlockAsync(
        PaymentSheet sheet, int expectedVersion, CancellationToken ct)
    {
        if (sheet.Status != PaymentSheetSigningDocumentHandler.ApprovedStatus)
        {
            return new(StatusCodes.Status409Conflict,
                ErrorCode: "signing.payment_sheet_not_approved",
                ErrorMessage: "Chỉ gửi ký điện tử được Bảng thanh toán ở trạng thái Đã duyệt.");
        }

        if (sheet.Version != expectedVersion)
        {
            return new(StatusCodes.Status409Conflict,
                ErrorCode: "signing.version_mismatch",
                ErrorMessage: "Hồ sơ vừa được cập nhật. Vui lòng tải lại trước khi gửi ký.");
        }

        return await adjustments.FindOpenAsync(sheet.Id, ct) is { } open
            ? new(StatusCodes.Status409Conflict,
                ErrorCode: "signing.payment_sheet_has_open_adjustment",
                ErrorMessage: OpenAdjustmentMessage(open))
            : null;
    }

    private static string OpenAdjustmentMessage(OpenPaymentSheetAdjustment open) =>
        $"Bảng thanh toán đang có hồ sơ điều chỉnh / hủy {open.Code} chưa xử lý xong nên không gửi ký được.";

    private async Task<(string PdfFilePath, string PdfHash)> PreparePdfAsync(Guid id, CancellationToken ct)
    {
        var detail = (await operations.DetailAsync(id, ct))!;
        await using var stream = new MemoryStream(PaymentSheetPdf.Render(detail, clock.GetUtcNow()));
        var stored = await storage.SaveAsync(
            Guid.NewGuid(),
            new FormFile(stream, 0, stream.Length, "file", $"{detail.Code}.pdf")
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/pdf",
            },
            ct);
        return (stored.StoragePath, stored.ChecksumSha256);
    }

    private static SigningOperationResult<T> NotFound<T>() => new(
        StatusCodes.Status404NotFound,
        ErrorCode: "signing.payment_sheet_not_found",
        ErrorMessage: "Không tìm thấy Bảng thanh toán.");
}
