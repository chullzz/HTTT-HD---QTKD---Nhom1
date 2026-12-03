using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Approvals;

public record AffectedApprovalDocument(
    Guid ApprovalInstanceId, string DocumentType, Guid DocumentId, string StepName, bool HasOtherApprover);

public sealed class ApprovalPermissionImpact(AppDbContext db)
{
    public static bool CanDecide(IReadOnlyList<string> codes) =>
        codes.Contains(Permissions.ApprovalView) && codes.Contains(Permissions.ApprovalReview);

    public async Task<AffectedApprovalDocument[]> FindAsync(Guid roleId, CancellationToken ct)
    {
        var candidates = await LoadCandidatesAsync(ct);
        return Affected(candidates, candidate => candidate.RoleId == roleId);
    }

    /// <summary>Hồ sơ đang chờ duyệt mà Người dùng này là Người duyệt; <c>HasOtherApprover</c> xét các Người duyệt còn lại.</summary>
    public async Task<AffectedApprovalDocument[]> FindForUserAsync(Guid userId, CancellationToken ct)
    {
        var candidates = await LoadCandidatesAsync(ct);
        candidates.AddRange(await LoadUpcomingCandidatesAsync(ct));
        return Affected(candidates, candidate => candidate.UserId == userId);
    }

    private static AffectedApprovalDocument[] Affected(List<Candidate> candidates, Func<Candidate, bool> isTarget) =>
        candidates
            .GroupBy(candidate => new { candidate.ApprovalInstanceId, candidate.DocumentType, candidate.DocumentId, candidate.StepName })
            // Chỉ tính Hồ sơ mà đối tượng đang duyệt được: mất quyền duyệt rồi thì gỡ/khóa không làm Hồ sơ kẹt thêm.
            .Where(group => group.Any(candidate => isTarget(candidate) && CanDecide(candidate.Permissions ?? [])))
            .Select(group => new AffectedApprovalDocument(
                group.Key.ApprovalInstanceId, group.Key.DocumentType, group.Key.DocumentId, group.Key.StepName,
                group.Any(candidate => !isTarget(candidate) && CanDecide(candidate.Permissions ?? []))))
            .OrderBy(document => document.ApprovalInstanceId)
            .ToArray();

    private Task<List<Candidate>> LoadCandidatesAsync(CancellationToken ct) => (
        from approver in db.Set<ApprovalStepApprover>().AsNoTracking()
        join user in db.Set<User>().WithoutLockedAccounts() on approver.UserId equals user.Id
        let step = approver.ApprovalInstanceStep
        where step.Status == ApprovalStepStatus.InProgress
            && step.ApprovalInstance.Status == ApprovalInstanceStatus.Running
        select new Candidate(
            step.ApprovalInstanceId,
            step.ApprovalInstance.DocumentType,
            step.ApprovalInstance.DocumentId,
            step.WorkflowStep.Name,
            user.Id,
            user.RoleId,
            user.Role.Permissions)).ToListAsync(ct);

    /// <summary>Ứng viên của các bước chưa tới: danh sách Người duyệt chỉ chốt khi Lượt duyệt vào bước nên suy ra từ Bước duyệt, giống lúc chốt.</summary>
    private Task<List<Candidate>> LoadUpcomingCandidatesAsync(CancellationToken ct) => (
        from step in db.Set<ApprovalInstanceStep>().AsNoTracking()
        from user in db.Set<User>().WithoutLockedAccounts()
        where step.Status == ApprovalStepStatus.Pending
            && step.ApprovalInstance.Status == ApprovalInstanceStatus.Running
            && user.Id != step.ApprovalInstance.SubmittedByUserId
            && ((step.WorkflowStep.ApproverUserId != null && user.Id == step.WorkflowStep.ApproverUserId)
                || (step.WorkflowStep.ApproverUserId == null && user.Role.Code == step.WorkflowStep.ApproverRoleCode))
        select new Candidate(
            step.ApprovalInstanceId,
            step.ApprovalInstance.DocumentType,
            step.ApprovalInstance.DocumentId,
            step.WorkflowStep.Name,
            user.Id,
            user.RoleId,
            user.Role.Permissions)).ToListAsync(ct);

    private sealed record Candidate(
        Guid ApprovalInstanceId, string DocumentType, Guid DocumentId, string StepName,
        Guid UserId, Guid RoleId, string[]? Permissions);
}
