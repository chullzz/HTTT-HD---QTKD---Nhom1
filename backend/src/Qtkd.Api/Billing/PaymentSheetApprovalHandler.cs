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
    public const string CustomerAgreedStatus = "CustomerAgreed";
    public const string PendingApprovalStatus = "PendingApproval";
    public const string RejectedStatus = "Rejected";

    public string DocumentType => ApprovalSeed.PaymentSheetDocumentType;

    // shortcut: chỉ dựa vào trạng thái Khách hàng đồng ý, TASK-90 bổ sung kiểm tra đối soát đầy đủ (PAY-04) tại đây.
    public Task<bool> CanSubmitAsync(Guid documentId, Guid submittedByUserId, CancellationToken cancellationToken) =>
        db.Set<PaymentSheet>().AnyAsync(
            s => s.Id == documentId && s.CreatedBy == submittedByUserId && s.Status == CustomerAgreedStatus,
            cancellationToken);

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
        TransitionAsync(documentId, PendingApprovalStatus, PaymentSheetSigningDocumentHandler.ApprovedStatus, cancellationToken);

    public Task OnRevisionRequestedAsync(Guid documentId, CancellationToken cancellationToken) =>
        TransitionAsync(documentId, PendingApprovalStatus, PaymentSheetSigningDocumentHandler.RevisionRequestedStatus, cancellationToken);

    public Task OnRejectedAsync(Guid documentId, CancellationToken cancellationToken) =>
        TransitionAsync(documentId, PendingApprovalStatus, RejectedStatus, cancellationToken);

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
