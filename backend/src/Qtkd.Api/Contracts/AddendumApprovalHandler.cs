using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Contracts;

/// <summary>
/// Nối Phụ lục hợp đồng với module Phê duyệt dùng chung (ADR 0005, ADR 0014, TASK-58.1).
/// Trạng thái Phụ lục đổi trong cùng transaction với Lượt duyệt; Hợp đồng gốc không đổi ở bất kỳ quyết định nào.
/// </summary>
public sealed class AddendumApprovalHandler(AppDbContext db) : IDocumentApprovalHandler
{
    public string DocumentType => ApprovalSeed.AddendumDocumentType;

    /// <summary>
    /// Đúng Người phụ trách, Phụ lục Nháp hoặc Yêu cầu sửa, Hợp đồng gốc Đã duyệt hoặc Hiệu lực,
    /// và đạt <see cref="AddendumSubmissionValidator"/>.
    /// </summary>
    public async Task<bool> CanSubmitAsync(Guid documentId, Guid submittedByUserId, CancellationToken cancellationToken)
    {
        var addendum = await db.Set<Contract>().AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == documentId && c.IsAddendum, cancellationToken);
        if (addendum is null
            || addendum.CreatedBy != submittedByUserId
            || addendum.Status is not (ContractStatus.Draft or ContractStatus.RevisionRequested))
        {
            return false;
        }

        var parent = await db.Set<Contract>().AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == addendum.ParentContractId && !c.IsAddendum, cancellationToken);
        if (parent is null || parent.Status is not (ContractStatus.Approved or ContractStatus.Active))
        {
            return false;
        }

        var errors = await AddendumSubmissionValidator.ValidateAsync(db, addendum, parent, cancellationToken);
        return errors.Count == 0;
    }

    public Task OnSubmittedAsync(Guid documentId, CancellationToken cancellationToken)
        => ContractApprovalHandler.SetStatusAsync(db, documentId, ContractStatus.PendingApproval, cancellationToken);

    public Task OnApprovedAsync(Guid documentId, CancellationToken cancellationToken)
        => ContractApprovalHandler.SetStatusAsync(db, documentId, ContractStatus.Approved, cancellationToken);

    public Task OnRevisionRequestedAsync(Guid documentId, CancellationToken cancellationToken)
        => ContractApprovalHandler.SetStatusAsync(db, documentId, ContractStatus.RevisionRequested, cancellationToken);

    public Task OnRejectedAsync(Guid documentId, CancellationToken cancellationToken)
        => ContractApprovalHandler.SetStatusAsync(db, documentId, ContractStatus.Rejected, cancellationToken);
}
