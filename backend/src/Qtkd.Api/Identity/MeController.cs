using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Identity;

public record UserSummary(
    Guid Id,
    string FullName,
    string Email,
    string DepartmentName,
    string RoleCode,
    string RoleName,
    IReadOnlyList<string> Permissions,
    bool MustChangePassword);

/// <summary>Thông tin người dùng đang đăng nhập.</summary>
[ApiController]
[Route("api/me")]
public class MeController(AppDbContext db, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<UserSummary>> Get(CancellationToken cancellationToken)
    {
        var permissions = currentUser.PermissionCodes;
        var me = await db.Set<User>()
            .AsNoTracking()
            .Where(u => u.Id == currentUser.Id)
            .Select(u => new UserSummary(u.Id, u.FullName, u.Email, u.Department.Name, u.Role.Code, u.Role.Name, permissions, u.MustChangePassword))
            .SingleOrDefaultAsync(cancellationToken);

        return me is null ? Unauthorized() : me;
    }
}
