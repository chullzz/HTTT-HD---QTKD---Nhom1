using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Identity;

/// <summary>Coordinates changes to role grants with transactions that snapshot approval steps.</summary>
public sealed class RolePermissionAccess(AppDbContext db)
{
    /// <summary>Keep role grants stable until the caller commits its approval transaction.</summary>
    public Task LockForApprovalAsync(CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync("LOCK TABLE roles IN SHARE MODE", ct);

    /// <summary>Serialize edits that could remove the last administrator or approver.</summary>
    internal Task LockForEditAsync(CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync("LOCK TABLE roles IN SHARE ROW EXCLUSIVE MODE", ct);

    internal static bool IsAdministrator(string[]? permissions) =>
        permissions is not null
        && permissions.Contains(Permissions.RoleView)
        && permissions.Contains(Permissions.RoleManage);

    internal async Task<bool> HasOtherAdministratorAsync(Guid? excludedUserId, Guid? excludedRoleId, CancellationToken ct)
    {
        var query = db.Set<User>().AsNoTracking().WithoutLockedAccounts();
        if (excludedUserId is { } userId)
            query = query.Where(user => user.Id != userId);
        if (excludedRoleId is { } roleId)
            query = query.Where(user => user.RoleId != roleId);

        var otherRoles = await query
            .Select(user => user.Role.Permissions)
            .Distinct()
            .ToListAsync(ct);
        return otherRoles.Any(IsAdministrator);
    }
}
