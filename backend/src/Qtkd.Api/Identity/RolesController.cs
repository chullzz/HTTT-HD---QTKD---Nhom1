using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Identity;

public record RoleDetails(Guid Id, string Code, string Name, string? Description, int UserCount, string[] PermissionCodes);

public record CreateRoleRequest(string? Code, string? Name, string? Description, string[]? PermissionCodes);

public record UpdateRoleRequest(
    string? Name, string? Description, string[]? PermissionCodes, Guid[]? ConfirmedApprovalInstanceIds);

[ApiController]
[Route("api/v1/roles")]
public partial class RolesController(
    AppDbContext db, ICurrentUser currentUser, ApprovalPermissionImpact approvalImpact) : ControllerBase
{
    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,49}$")]
    private static partial Regex RoleCodePattern();

    [HttpGet("/api/v1/permissions")]
    [RequirePermission(Permissions.RoleView)]
    public IReadOnlyList<string> GetPermissions() => Permissions.All;

    [HttpGet]
    [RequirePermission(Permissions.RoleView)]
    public async Task<IReadOnlyList<RoleDetails>> List([FromQuery] string? q, CancellationToken ct)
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

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.RoleView)]
    public async Task<ActionResult<RoleDetails>> Get(Guid id, CancellationToken ct)
    {
        var row = await ReadRoles(db.Set<Role>().AsNoTracking().Where(role => role.Id == id)).SingleOrDefaultAsync(ct);
        return row is null ? NotFound() : ToDetails(row.Role, row.UserCount);
    }

    [HttpPost]
    [RequirePermission(Permissions.RoleManage)]
    public async Task<ActionResult<RoleDetails>> Create(CreateRoleRequest request, CancellationToken ct)
    {
        var code = request.Code?.Trim().ToUpperInvariant();
        ValidateRole(request.Name, request.PermissionCodes);
        if (code is null || !RoleCodePattern().IsMatch(code))
        {
            ModelState.AddModelError("code", "Mã Vai trò phải bắt đầu bằng chữ cái và chỉ gồm chữ cái, chữ số hoặc dấu gạch dưới, tối đa 50 ký tự.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var role = new Role
        {
            Id = Guid.NewGuid(),
            Code = code!,
            Name = request.Name!.Trim(),
            Description = NormalizeDescription(request.Description),
            Permissions = JsonSerializer.Serialize(request.PermissionCodes!.Distinct(StringComparer.Ordinal)),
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
            return Problem("Mã Vai trò đã tồn tại.", statusCode: StatusCodes.Status409Conflict);
        }

        return CreatedAtAction(nameof(Get), new { id = role.Id }, after);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.RoleManage)]
    public async Task<ActionResult<RoleDetails>> Update(Guid id, UpdateRoleRequest request, CancellationToken ct)
    {
        ValidateRole(request.Name, request.PermissionCodes);
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Serialize changes that could remove the final administrator or approver.
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE roles IN SHARE ROW EXCLUSIVE MODE", ct);

        var role = await db.Set<Role>().SingleOrDefaultAsync(role => role.Id == id, ct);
        if (role is null)
        {
            return NotFound();
        }

        var userCount = await db.Set<User>().CountAsync(user => user.RoleId == id, ct);
        var before = ToDetails(role, userCount);
        var next = request.PermissionCodes!.Distinct(StringComparer.Ordinal).ToArray();

        if (IsAdmin(before.PermissionCodes) && !IsAdmin(next) && !await HasOtherAdmin(id, ct))
        {
            return Problem("Không được gỡ Quyền của người quản trị cuối cùng.", statusCode: StatusCodes.Status409Conflict);
        }

        if (ApprovalPermissionImpact.CanDecide(before.PermissionCodes) && !ApprovalPermissionImpact.CanDecide(next))
        {
            var affected = await approvalImpact.FindAsync(id, ct);
            var blocked = affected.Any(document => !document.HasOtherApprover);
            var confirmed = request.ConfirmedApprovalInstanceIds ?? [];
            if (blocked || affected.Any(document => !confirmed.Contains(document.ApprovalInstanceId)))
            {
                return Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = blocked
                        ? "Không thể gỡ Quyền của Người duyệt hợp lệ cuối cùng."
                        : "Cần xác nhận các Hồ sơ đang chờ duyệt bị ảnh hưởng.",
                    Extensions = { ["affectedDocuments"] = affected }
                });
            }
        }

        role.Name = request.Name!.Trim();
        role.Description = NormalizeDescription(request.Description);
        role.Permissions = JsonSerializer.Serialize(next);
        var after = ToDetails(role, userCount);
        AddAudit("UpdateRole", before, after);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return after;
    }

    private IQueryable<RoleRow> ReadRoles(IQueryable<Role> roles) =>
        roles.Select(role => new RoleRow(role, db.Set<User>().Count(user => user.RoleId == role.Id)));

    private void ValidateRole(string? name, string[]? permissionCodes)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200)
        {
            ModelState.AddModelError("name", "Tên Vai trò phải có từ 1 đến 200 ký tự.");
        }

        if (permissionCodes is null || permissionCodes.Length == 0 || permissionCodes.Any(code => !Permissions.All.Contains(code)))
        {
            ModelState.AddModelError("permissionCodes", "Chọn ít nhất một Quyền hợp lệ từ danh sách.");
        }
    }

    private async Task<bool> HasOtherAdmin(Guid roleId, CancellationToken ct)
    {
        var otherRoles = await db.Set<User>().AsNoTracking()
            .Where(user => user.RoleId != roleId && (user.Status == null || user.Status.ToLower() != UserStatuses.Locked.ToLowerInvariant()))
            .Select(user => user.Role.Permissions)
            .Distinct()
            .ToListAsync(ct);
        return otherRoles.Any(permissions => IsAdmin(Permissions.Read(permissions)));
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

    private static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    private static RoleDetails ToDetails(Role role, int userCount) =>
        new(role.Id, role.Code, role.Name, role.Description, userCount, Permissions.Read(role.Permissions));

    private sealed record RoleRow(Role Role, int UserCount);
}
