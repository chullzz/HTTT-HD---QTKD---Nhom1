using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Identity;

public record RoleDetails(Guid Id, string Code, string Name, string? Description, int UserCount, string[] PermissionCodes);

internal record RoleValues(string Name, string? Description, string[] PermissionCodes);

internal sealed class RoleConflictException(string message, AffectedApprovalDocument[]? affectedDocuments = null)
    : Exception(message)
{
    public AffectedApprovalDocument[]? AffectedDocuments { get; } = affectedDocuments;
}

public sealed class RoleManagement(
    AppDbContext db, ICurrentUser currentUser, RolePermissionAccess rolePermissions, ApprovalPermissionImpact approvalImpact)
{
    internal async Task<IReadOnlyList<RoleDetails>> ListAsync(string? q, CancellationToken ct)
    {
        var roles = db.Set<Role>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var query = q.Trim().ToLowerInvariant();
            roles = roles.Where(role => role.Code.ToLower().Contains(query) || role.Name.ToLower().Contains(query));
        }

        var rows = await ReadRoles(roles.OrderBy(role => role.Code)).ToListAsync(ct);
        return rows.Select(row => ToDetails(row.Role, row.UserCount)).ToList();
    }

    internal async Task<RoleDetails?> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await ReadRoles(db.Set<Role>().AsNoTracking().Where(role => role.Id == id)).SingleOrDefaultAsync(ct);
        return row is null ? null : ToDetails(row.Role, row.UserCount);
    }

    internal async Task<RoleDetails> CreateAsync(string code, RoleValues values, CancellationToken ct)
    {
        var role = new Role
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = values.Name,
            Description = values.Description,
            Permissions = values.PermissionCodes,
            CreatedAt = DateTimeOffset.UtcNow
        };
        var after = ToDetails(role, 0);
        db.Add(role);
        AddAudit("CreateRole", null, after);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_roles_code" })
        {
            throw new RoleConflictException("Mã Vai trò đã tồn tại.");
        }

        return after;
    }

    internal async Task<RoleDetails?> UpdateAsync(
        Guid id, RoleValues values, Guid[] confirmedApprovalInstanceIds, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await rolePermissions.LockForEditAsync(ct);

        var role = await db.Set<Role>().SingleOrDefaultAsync(role => role.Id == id, ct);
        if (role is null)
        {
            return null;
        }

        var userCount = await db.Set<User>().CountAsync(user => user.RoleId == id, ct);
        var before = ToDetails(role, userCount);
        var next = values.PermissionCodes;

        if (IsAdmin(before.PermissionCodes) && !IsAdmin(next) && !await HasOtherAdmin(id, ct))
        {
            throw new RoleConflictException("Không được gỡ Quyền của người quản trị cuối cùng.");
        }

        if (ApprovalPermissionImpact.CanDecide(before.PermissionCodes) && !ApprovalPermissionImpact.CanDecide(next))
        {
            var affected = await approvalImpact.FindAsync(id, ct);
            if (affected.Any(document => !document.HasOtherApprover))
            {
                throw new RoleConflictException("Không thể gỡ Quyền của Người duyệt hợp lệ cuối cùng.", affected);
            }

            if (affected.Any(document => !confirmedApprovalInstanceIds.Contains(document.ApprovalInstanceId)))
            {
                throw new RoleConflictException("Cần xác nhận các Hồ sơ đang chờ duyệt bị ảnh hưởng.", affected);
            }
        }

        role.Name = values.Name;
        role.Description = values.Description;
        role.Permissions = next;
        var after = ToDetails(role, userCount);
        AddAudit("UpdateRole", before, after);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return after;
    }

    private IQueryable<RoleRow> ReadRoles(IQueryable<Role> roles) =>
        roles.Select(role => new RoleRow(role, db.Set<User>().Count(user => user.RoleId == role.Id)));

    private async Task<bool> HasOtherAdmin(Guid roleId, CancellationToken ct)
    {
        var otherRoles = await db.Set<User>().AsNoTracking().WithoutLockedAccounts()
            .Where(user => user.RoleId != roleId)
            .Select(user => user.Role.Permissions)
            .Distinct()
            .ToListAsync(ct);
        return otherRoles.Any(permissions => IsAdmin(permissions ?? []));
    }

    private static bool IsAdmin(string[] permissions) =>
        permissions.Contains(Permissions.RoleView) && permissions.Contains(Permissions.RoleManage);

    private void AddAudit(string action, RoleDetails? before, RoleDetails after) =>
        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = currentUser.Id,
            Action = action,
            EntityType = nameof(Role),
            EntityId = after.Id,
            EntityCode = after.Code,
            ChangesJson = JsonSerializer.Serialize(new { Before = before, After = after })
        });

    private static RoleDetails ToDetails(Role role, int userCount) =>
        new(role.Id, role.Code, role.Name, role.Description, userCount, role.Permissions ?? []);

    private sealed record RoleRow(Role Role, int UserCount);
}
