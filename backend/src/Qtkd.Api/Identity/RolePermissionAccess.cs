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
}
