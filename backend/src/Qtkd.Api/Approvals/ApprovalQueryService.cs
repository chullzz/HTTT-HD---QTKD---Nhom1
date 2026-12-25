using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Approvals;

/// <summary>Các truy vấn chỉ đọc của module Phê duyệt cho người đang đăng nhập (PB-04, UC-04).</summary>
public interface IApprovalQueryService
{
    /// <summary>Hồ sơ có bước hiện tại chứa người đang đăng nhập trong danh sách Người duyệt đã chốt (APR-01).</summary>
    Task<IReadOnlyList<PendingApprovalItem>> GetPendingAsync(CancellationToken cancellationToken);

    Task<ApprovalInstanceDetail> GetDetailAsync(Guid instanceId, CancellationToken cancellationToken);

    Task<ApprovalAttachmentFile> OpenAttachmentAsync(Guid instanceId, Guid attachmentId, CancellationToken cancellationToken);
}

public sealed class ApprovalQueryService(
    AppDbContext db,
    ICurrentUser currentUser,
    IAttachmentStorage storage,
    IEnumerable<IApprovalDocumentReader> readers) : IApprovalQueryService
{
    public async Task<IReadOnlyList<PendingApprovalItem>> GetPendingAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Id;
        var rows = await db.Set<ApprovalInstanceStep>()
            .AsNoTracking()
            .Where(s => s.Status == ApprovalStepStatus.InProgress
                && s.ApprovalInstance.Status == ApprovalInstanceStatus.Running
                && s.Approvers.Any(a => a.UserId == userId))
            .OrderByDescending(s => s.ApprovalInstance.SubmittedAtUtc)
            .Select(s => new
            {
                s.ApprovalInstanceId,
                s.ApprovalInstance.DocumentType,
                s.ApprovalInstance.DocumentId,
                s.ApprovalInstance.SubmittedByUserId,
                s.ApprovalInstance.SubmittedAtUtc,
                PreviousStepCompletedAtUtc = s.ApprovalInstance.Steps
                    .Where(p => p.OrderNo < s.OrderNo)
                    .Max(p => p.CompletedAtUtc),
                s.OrderNo,
                StepName = s.WorkflowStep.Name,
            })
            .ToListAsync(cancellationToken);

        var names = await LoadUserNamesAsync(rows.Select(r => r.SubmittedByUserId), cancellationToken);
        var items = new List<PendingApprovalItem>();
        foreach (var group in rows.GroupBy(r => r.DocumentType))
        {
            var reader = FindReader(group.Key);
            if (reader is null)
            {
                continue;
            }

            var summaries = await reader.GetSummariesAsync(group.Select(r => r.DocumentId).ToList(), cancellationToken);
            foreach (var row in group)
            {
                // Không còn đọc được Hồ sơ thì không có gì để người duyệt mở.
                if (summaries.TryGetValue(row.DocumentId, out var summary))
                {
                    items.Add(new PendingApprovalItem(
                        row.ApprovalInstanceId,
                        row.DocumentType,
                        reader.DocumentTypeName,
                        row.DocumentId,
                        summary.Code,
                        summary.Name,
                        summary.CustomerName,
                        summary.CustomerTaxCode,
                        names.GetValueOrDefault(row.SubmittedByUserId, string.Empty),
                        row.SubmittedAtUtc,
                        row.PreviousStepCompletedAtUtc ?? row.SubmittedAtUtc,
                        row.OrderNo,
                        row.StepName));
                }
            }
        }

        return items.OrderByDescending(i => i.SubmittedAtUtc).ToList();
    }

    public async Task<ApprovalInstanceDetail> GetDetailAsync(Guid instanceId, CancellationToken cancellationToken)
    {
        var (instance, reader, document) = await LoadViewableAsync(instanceId, cancellationToken);

        var rounds = await db.Set<ApprovalInstance>()
            .AsNoTracking()
            .AsSplitQuery()
            .Include(i => i.Steps).ThenInclude(s => s.Approvers)
            .Include(i => i.Steps).ThenInclude(s => s.WorkflowStep)
            .Where(i => i.DocumentType == instance.DocumentType && i.DocumentId == instance.DocumentId)
            .OrderByDescending(i => i.SubmittedAtUtc)
            .ToListAsync(cancellationToken);

        var userIds = rounds.Select(r => r.SubmittedByUserId)
            .Concat(rounds.SelectMany(r => r.Steps).SelectMany(s => s.Approvers).Select(a => a.UserId))
            .Concat(rounds.SelectMany(r => r.Steps).Where(s => s.CompletedByUserId is not null).Select(s => s.CompletedByUserId!.Value));
        var names = await LoadUserNamesAsync(userIds, cancellationToken);

        var attachments = document.Attachments
            .OrderBy(a => a.UploadedAt)
            .ThenBy(a => a.FileName)
            .Select(a => new ApprovalAttachmentInfo(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt))
            .ToList();

        var current = rounds.Single(r => r.Id == instanceId);
        var isActionable = reader.SupportsDecisions && IsCurrentApprover(current);

        return new ApprovalInstanceDetail(
            current.Id,
            current.DocumentType,
            reader.DocumentTypeName,
            document.Code,
            document.Name,
            document.Fields,
            attachments,
            ToRound(current, names),
            rounds.Where(r => r.Id != instanceId).Select(r => ToRound(r, names)).ToList(),
            isActionable,
            isActionable ? null : !reader.SupportsDecisions ? "Hồ sơ này hiện chỉ hỗ trợ xem và theo dõi tiến độ." : DescribeReadOnlyReason(current),
            document.Comparison,
            document.Tables);
    }

    public async Task<ApprovalAttachmentFile> OpenAttachmentAsync(Guid instanceId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var (_, _, document) = await LoadViewableAsync(instanceId, cancellationToken);

        // Tệp phải thuộc đúng Hồ sơ của Lượt duyệt: quyền xem Hồ sơ này không mở được tệp của Hồ sơ khác.
        var attachment = document.Attachments.SingleOrDefault(a => a.Id == attachmentId)
            ?? throw new ApprovalNotFoundException("Không tìm thấy Tệp đính kèm.");

        var content = storage.OpenRead(attachment.StoragePath)
            ?? throw new ApprovalNotFoundException("Tệp đính kèm không còn trên máy chủ.");

        return new ApprovalAttachmentFile(content, attachment.FileName, attachment.ContentType);
    }

    /// <summary>Phân quyền theo ngữ cảnh (UC-04 A6, đề bài mục 5.5): người tham gia Lượt duyệt, hoặc Loại hồ sơ cho phép xem.</summary>
    private async Task<(ApprovalInstance Instance, IApprovalDocumentReader Reader, ApprovalDocumentContent Document)> LoadViewableAsync(
        Guid instanceId,
        CancellationToken cancellationToken)
    {
        var instance = await db.Set<ApprovalInstance>()
            .AsNoTracking()
            .Include(i => i.Steps).ThenInclude(s => s.Approvers)
            .SingleOrDefaultAsync(i => i.Id == instanceId, cancellationToken)
            ?? throw new ApprovalNotFoundException("Không tìm thấy Lượt duyệt.");

        var reader = FindReader(instance.DocumentType)
            ?? throw new ApprovalNotFoundException($"Chưa đọc được Loại hồ sơ '{instance.DocumentType}'.");
        var document = await reader.GetContentAsync(instance.DocumentId, cancellationToken)
            ?? throw new ApprovalNotFoundException("Không tìm thấy Hồ sơ của Lượt duyệt.");

        var canViewAsApprover = currentUser.HasPermission(Permissions.ApprovalView)
            && instance.Steps.Any(s => s.Approvers.Any(a => a.UserId == currentUser.Id));
        if (!canViewAsApprover && !reader.CanView(document, currentUser))
        {
            throw new ApprovalForbiddenException("Bạn không có quyền xem Hồ sơ này.");
        }

        return (instance, reader, document);
    }

    private bool IsCurrentApprover(ApprovalInstance instance) =>
        currentUser.HasPermission(Permissions.ApprovalView)
        && currentUser.HasPermission(Permissions.ApprovalReview)
        && instance.Status == ApprovalInstanceStatus.Running
        && instance.Steps.Any(s => s.Status == ApprovalStepStatus.InProgress && s.Approvers.Any(a => a.UserId == currentUser.Id));

    /// <summary>Lý do người xem chỉ được đọc (UC-04 A5, A6; APR-02).</summary>
    private string DescribeReadOnlyReason(ApprovalInstance instance)
    {
        if (instance.Status != ApprovalInstanceStatus.Running)
        {
            return "Lượt duyệt đã kết thúc, Hồ sơ không còn chờ xử lý.";
        }

        if (instance.Steps.Any(s => s.Status == ApprovalStepStatus.InProgress
            && s.Approvers.Any(a => a.UserId == currentUser.Id)))
        {
            return "Bạn không có Quyền xử lý Hồ sơ này.";
        }

        return instance.Steps.Any(s => s.Status == ApprovalStepStatus.Completed && s.Approvers.Any(a => a.UserId == currentUser.Id))
            ? "Bước duyệt này đã được xử lý, Hồ sơ không còn chờ bạn."
            : "Hồ sơ không được giao cho bạn ở bước hiện tại, bạn chỉ được xem.";
    }

    private static ApprovalRound ToRound(ApprovalInstance instance, Dictionary<Guid, string> names) =>
        new(
            instance.Id,
            instance.Status.ToString(),
            names.GetValueOrDefault(instance.SubmittedByUserId, string.Empty),
            instance.SubmittedAtUtc,
            instance.CompletedAtUtc,
            instance.Steps
                .OrderBy(s => s.OrderNo)
                .Select(s => new ApprovalStepProgress(
                    s.OrderNo,
                    s.WorkflowStep.Name,
                    s.Status.ToString(),
                    s.Approvers.Select(a => names.GetValueOrDefault(a.UserId, string.Empty)).Order().ToList(),
                    s.CompletedByUserId is { } id ? names.GetValueOrDefault(id) : null,
                    s.CompletedAtUtc,
                    s.Action?.ToString(),
                    s.Reason))
                .ToList(),
            instance.WorkflowVersionNumber);

    private IApprovalDocumentReader? FindReader(string documentType) =>
        readers.SingleOrDefault(r => r.DocumentType == documentType);

    private async Task<Dictionary<Guid, string>> LoadUserNamesAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToList();
        return await db.Set<User>()
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);
    }
}
