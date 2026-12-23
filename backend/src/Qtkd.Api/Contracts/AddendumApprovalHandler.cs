using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Contracts;

/// <summary>
/// Hằng số loại sự kiện Outbox của luồng phê duyệt Phụ lục hợp đồng (UC-28, APR-05, APR-07, TASK-61).
/// </summary>
public static class AddendumOutboxEventTypes
{
    public const string Approved = "AddendumApproved";
    public const string PriceListUpdateRequired = "AddendumPriceListUpdateRequired";
    public const string RevisionRequested = "AddendumRevisionRequested";
    public const string Rejected = "AddendumRejected";
}

/// <summary>
/// Nối Phụ lục hợp đồng với module Phê duyệt dùng chung (ADR 0005, ADR 0014, TASK-58.1, TASK-61).
/// Trạng thái Phụ lục và sự kiện Outbox được lưu trong cùng transaction với Lượt duyệt;
/// Hợp đồng gốc không đổi ở bất kỳ quyết định nào.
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

    public async Task OnApprovedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var addendum = await LoadAddendumAsync(documentId, cancellationToken);
        // Khóa chia sẻ dòng Hợp đồng gốc để chặn race condition với thao tác Hủy / Hết hạn / cập nhật hạn đồng thời (READ COMMITTED).
        // Thứ tự khóa: approval_instances (FOR UPDATE ở ApprovalService) → contracts (FOR SHARE).
        if (db.Database.IsNpgsql() && addendum.ParentContractId is { } parentId)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM contracts WHERE id = {parentId} FOR SHARE",
                cancellationToken);
        }

        var parent = await db.Set<Contract>().AsNoTracking()
            .Where(c => c.Id == addendum.ParentContractId && !c.IsAddendum)
            .Select(c => new { c.Status, c.ExpiryDate })
            .SingleOrDefaultAsync(cancellationToken);

        if (parent is null || parent.Status is not (ContractStatus.Approved or ContractStatus.Active))
        {
            throw new ApprovalConflictException(
                "Hợp đồng gốc không còn ở trạng thái Đã duyệt hoặc Hiệu lực, không thể phê duyệt phụ lục. Hãy chọn Từ chối.");
        }

        var changeTypes = AddendumRules.ParseChangeTypes(addendum.ChangeTypes);
        if (changeTypes.Contains(AddendumRules.TermChange)
            && addendum.ExpiryDate is { } newEnd
            && parent.ExpiryDate is { } currentEnd
            && newEnd <= currentEnd)
        {
            throw new ApprovalConflictException(
                "Ngày kết thúc mới của phụ lục không còn sau ngày kết thúc hiện tại của hợp đồng gốc. Hãy chọn Yêu cầu sửa hoặc Từ chối.");
        }

        var now = DateTimeOffset.UtcNow;
        SetAddendumStatus(addendum, ContractStatus.Approved, now);

        var (approvalInstanceId, note) = await LoadLatestDecisionAsync(documentId, ApprovalInstanceStatus.Approved, cancellationToken);
        AddOutboxEvent(addendum, AddendumOutboxEventTypes.Approved, changeTypes, approvalInstanceId, reason: note, now);

        // UC-28 hậu điều kiện & ADR 0014: nhắc NVKD tạo phiên bản Bảng giá mới khi Phụ lục đổi Đơn giá hoặc Bổ sung dịch vụ.
        if (changeTypes.Contains(AddendumRules.UnitPriceChange) || changeTypes.Contains(AddendumRules.AddServiceChange))
        {
            AddOutboxEvent(addendum, AddendumOutboxEventTypes.PriceListUpdateRequired, changeTypes, approvalInstanceId, reason: null, now);
        }
    }

    public async Task OnRevisionRequestedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var addendum = await LoadAddendumAsync(documentId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        SetAddendumStatus(addendum, ContractStatus.RevisionRequested, now);
        var (approvalInstanceId, reason) = await LoadLatestDecisionAsync(documentId, ApprovalInstanceStatus.RevisionRequested, cancellationToken);
        AddOutboxEvent(addendum, AddendumOutboxEventTypes.RevisionRequested, AddendumRules.ParseChangeTypes(addendum.ChangeTypes), approvalInstanceId, reason, now);
    }

    public async Task OnRejectedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var addendum = await LoadAddendumAsync(documentId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        SetAddendumStatus(addendum, ContractStatus.Rejected, now);
        var (approvalInstanceId, reason) = await LoadLatestDecisionAsync(documentId, ApprovalInstanceStatus.Rejected, cancellationToken);
        AddOutboxEvent(addendum, AddendumOutboxEventTypes.Rejected, AddendumRules.ParseChangeTypes(addendum.ChangeTypes), approvalInstanceId, reason, now);
    }

    private async Task<Contract> LoadAddendumAsync(Guid documentId, CancellationToken cancellationToken)
        => await db.Set<Contract>()
            .SingleOrDefaultAsync(c => c.Id == documentId && c.IsAddendum, cancellationToken)
            ?? throw new ApprovalNotFoundException("Không tìm thấy Phụ lục hợp đồng.");

    private async Task<(Guid? ApprovalInstanceId, string? Reason)> LoadLatestDecisionAsync(
        Guid addendumId,
        ApprovalInstanceStatus status,
        CancellationToken cancellationToken)
    {
        // ApprovalService đã SaveChanges trạng thái lượt duyệt và lý do bước vừa xong trong cùng transaction trước khi gọi handler.
        var latest = await db.Set<ApprovalInstance>().AsNoTracking()
            .Where(i => i.DocumentType == DocumentType && i.DocumentId == addendumId && i.Status == status)
            .OrderByDescending(i => i.CompletedAtUtc)
            .ThenByDescending(i => i.SubmittedAtUtc)
            .ThenByDescending(i => i.Id)
            .Select(i => new
            {
                i.Id,
                Reason = i.Steps
                    .Where(s => s.Status == ApprovalStepStatus.Completed)
                    .OrderByDescending(s => s.CompletedAtUtc)
                    .ThenByDescending(s => s.OrderNo)
                    .Select(s => s.Reason)
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        return (latest?.Id, latest?.Reason);
    }

    private static void SetAddendumStatus(Contract addendum, ContractStatus status, DateTimeOffset now)
    {
        addendum.Status = status;
        addendum.UpdatedAt = now;
        addendum.Version++;
    }

    private void AddOutboxEvent(
        Contract addendum,
        string eventType,
        List<string> changeTypes,
        Guid? approvalInstanceId,
        string? reason,
        DateTimeOffset now)
    {
        db.Add(new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = eventType,
            RelatedEntityType = nameof(Contract),
            RelatedEntityId = addendum.Id,
            Status = OutboxEventStatuses.Pending,
            Payload = JsonSerializer.Serialize(new
            {
                addendumId = addendum.Id,
                code = addendum.Code,
                parentContractId = addendum.ParentContractId,
                approvalInstanceId,
                recipientUserId = addendum.CreatedBy,
                effectiveDate = addendum.EffectiveDate,
                changeTypes,
                reason,
            }),
            CreatedAt = now,
        });
    }
}
