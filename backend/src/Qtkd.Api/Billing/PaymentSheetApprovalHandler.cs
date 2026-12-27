using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Billing;

/// <summary>
/// Nối Bảng thanh toán với module Phê duyệt dùng chung (UC-41, PB-43, ADR 0005).
/// Bảng thanh toán điều chỉnh chỉ đổi trạng thái của chính nó, không chạm bảng gốc (PAY-05).
/// </summary>
public sealed class PaymentSheetApprovalHandler(AppDbContext db, TimeProvider clock) : IDocumentApprovalHandler
{
    public const string WaitingCustomerStatus = "WaitingCustomer";
    public const string CustomerAgreedStatus = "CustomerAgreed";
    public const string CustomerDisputedStatus = "CustomerDisputed";
    public const string PendingApprovalStatus = "PendingApproval";
    public const string RejectedStatus = "Rejected";

    public string DocumentType => ApprovalSeed.PaymentSheetDocumentType;

    public async Task<bool> CanSubmitAsync(Guid documentId, Guid submittedByUserId, CancellationToken cancellationToken)
    {
        var sheet = await db.Set<PaymentSheet>().AsNoTracking()
            .SingleOrDefaultAsync(
                s => s.Id == documentId && s.CreatedBy == submittedByUserId && s.Status == CustomerAgreedStatus,
                cancellationToken);
        if (sheet is null) return false;

        if (await PaymentSheetValidation.IsPeriodPendingReReconciliationAsync(db, sheet.PeriodId, cancellationToken))
        {
            return false;
        }

        var lines = await db.Set<PaymentSheetLine>().AsNoTracking()
            .Where(l => l.PaymentSheetId == sheet.Id)
            .ToListAsync(cancellationToken);

        var pay04 = await PaymentSheetValidation.ValidatePay04Async(db, sheet, lines, cancellationToken);
        return pay04.IsValid;
    }

    public async Task OnSubmittedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var sheet = await TransitionAsync(documentId, CustomerAgreedStatus, PendingApprovalStatus, cancellationToken);
        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = sheet.CreatedBy,
            EntityType = nameof(PaymentSheet),
            EntityId = sheet.Id,
            EntityCode = sheet.Code,
            Action = "SubmitPaymentSheet",
            StatusBefore = CustomerAgreedStatus,
            StatusAfter = PendingApprovalStatus,
            CreatedAt = clock.GetUtcNow(),
        });
    }

    public Task OnApprovedAsync(Guid documentId, CancellationToken cancellationToken) =>
        CompleteAsync(documentId, PaymentSheetSigningDocumentHandler.ApprovedStatus,
            "đã được phê duyệt", "Bảng đủ điều kiện gửi ký điện tử.", cancellationToken);

    public Task OnRevisionRequestedAsync(Guid documentId, CancellationToken cancellationToken) =>
        CompleteAsync(documentId, PaymentSheetSigningDocumentHandler.RevisionRequestedStatus,
            "được yêu cầu sửa", "Xem lý do trong tiến độ duyệt của bảng.", cancellationToken);

    public Task OnRejectedAsync(Guid documentId, CancellationToken cancellationToken) =>
        CompleteAsync(documentId, RejectedStatus,
            "đã bị từ chối", "Xem lý do trong tiến độ duyệt của bảng.", cancellationToken);

    private async Task CompleteAsync(
        Guid documentId, string status, string outcome, string guidance, CancellationToken cancellationToken)
    {
        var sheet = await TransitionAsync(documentId, PendingApprovalStatus, status, cancellationToken);
        db.Add(new Notification
        {
            Id = Guid.NewGuid(),
            RecipientUserId = sheet.CreatedBy,
            Title = $"Bảng thanh toán {sheet.Code} {outcome}",
            Message = $"Bảng thanh toán {sheet.Code} {outcome}. {guidance}",
            NotificationType = $"PaymentSheet{status}",
            RelatedEntityType = nameof(PaymentSheet),
            RelatedEntityId = sheet.Id,
            CreatedAt = clock.GetUtcNow(),
        });
    }

    private async Task<PaymentSheet> TransitionAsync(Guid documentId, string from, string to, CancellationToken cancellationToken)
    {
        var sheet = await db.Set<PaymentSheet>().SingleOrDefaultAsync(s => s.Id == documentId, cancellationToken)
            ?? throw new ApprovalNotFoundException("Không tìm thấy Bảng thanh toán.");
        if (sheet.Status != from)
        {
            throw new ApprovalConflictException("Trạng thái Bảng thanh toán vừa thay đổi. Vui lòng tải lại.");
        }

        sheet.Status = to;
        sheet.Version++;
        sheet.UpdatedAt = clock.GetUtcNow();
        return sheet;
    }
}
