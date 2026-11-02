using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Identity;

/// <summary>
/// Danh sách người dùng cho ô "Đang đóng vai" của đăng nhập giả. Chỉ trả dữ liệu ở môi trường
/// Development; ở môi trường khác trả 404. Xóa khi có đăng nhập thật (PB-07).
/// </summary>
[ApiController]
[Route("api/dev/users")]
[AllowAnonymous]
public class DevUsersController(AppDbContext db, IWebHostEnvironment environment) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<UserSummary>>> List(CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        return await db.Set<User>()
            .AsNoTracking()
            .OrderBy(u => u.Department.Name)
            .ThenBy(u => u.FullName)
            .Select(u => new UserSummary(u.Id, u.FullName, u.Email, u.Department.Name, u.Role.Code, u.Role.Name))
            .ToListAsync(cancellationToken);
    }
}
