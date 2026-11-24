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
        var candidates = await (
            from approver in db.Set<ApprovalStepApprover>().AsNoTracking()
            join user in db.Set<User>().WithoutLockedAccounts() on approver.UserId equals user.Id
            let step = approver.ApprovalInstanceStep
            where step.Status == ApprovalStepStatus.InProgress
                && step.ApprovalInstance.Status == ApprovalInstanceStatus.Running
            select new
            {
                step.ApprovalInstanceId,
                step.ApprovalInstance.DocumentType,
                step.ApprovalInstance.DocumentId,
                StepName = step.WorkflowStep.Name,
                user.RoleId,
                user.Role.Permissions
            }).ToListAsync(ct);

        return candidates
            .GroupBy(candidate => new { candidate.ApprovalInstanceId, candidate.DocumentType, candidate.DocumentId, candidate.StepName })
            .Where(group => group.Any(candidate => candidate.RoleId == roleId))
            .Select(group => new AffectedApprovalDocument(
                group.Key.ApprovalInstanceId, group.Key.DocumentType, group.Key.DocumentId, group.Key.StepName,
                group.Any(candidate => candidate.RoleId != roleId && CanDecide(candidate.Permissions ?? []))))
            .OrderBy(document => document.ApprovalInstanceId)
            .ToArray();
    }
}
