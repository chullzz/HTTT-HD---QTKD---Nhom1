using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Identity;

public record UserListItem(Guid Id, string FullName, string Email, string? Username, string? Phone,
    string Status, string? JobTitle, Guid DepartmentId, string DepartmentName,
    Guid RoleId, string RoleCode, string RoleName);

public record UserDetails(Guid Id, string FullName, string Email, string? Username, string? Phone,
    string Status, string? JobTitle, Guid DepartmentId, string DepartmentName,
    Guid RoleId, string RoleCode, string RoleName, bool MustChangePassword,
    DateTimeOffset? CreatedAt, DateTimeOffset? UpdatedAt);

public record DepartmentOption(Guid Id, string Code, string Name);

public record RoleOption(Guid Id, string Code, string Name);

public record UserFormOptions(IReadOnlyList<DepartmentOption> Departments, IReadOnlyList<RoleOption> Roles);

/// <summary>
/// Quản lý Người dùng nội bộ (UC-08, PB-08). Phiên có Quyền <c>User.View</c> được xem danh sách và tùy chọn;
/// thao tác tạo/cập nhật yêu cầu Quyền <c>User.Manage</c>.
/// Không có endpoint xóa cứng: UC-08 A3.4 chuyển sang Khóa tài khoản (UC-22) để giữ Nhật ký thao tác.
/// </summary>
[ApiController]
[Route("api/v1/users")]
public class UsersController(AppDbContext db, ManageUsers manageUsers) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.UserView)]
    public async Task<ActionResult<List<UserListItem>>> List(
        [FromQuery] Guid? departmentId,
        [FromQuery] string? q,
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var query = db.Set<User>().AsNoTracking();
        if (departmentId is not null)
            query = query.Where(u => u.DepartmentId == departmentId);
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(u => u.Status == status.Trim());
        var keyword = q?.Trim();
        if (!string.IsNullOrEmpty(keyword))
            query = query.Where(u => EF.Functions.ILike(u.FullName, $"%{keyword}%")
                || EF.Functions.ILike(u.Email, $"%{keyword}%")
                || EF.Functions.ILike(u.Username!, $"%{keyword}%"));

        return await query
            .OrderBy(u => u.Department.Name)
            .ThenBy(u => u.FullName)
            .Select(u => new UserListItem(u.Id, u.FullName, u.Email, u.Username, u.Phone, u.Status!, u.JobTitle,
                u.DepartmentId, u.Department.Name, u.RoleId, u.Role.Code, u.Role.Name))
            .ToListAsync(cancellationToken);
    }

    /// <summary>Dữ liệu cho form tạo/sửa: danh sách Phòng ban và Vai trò đang khai báo.</summary>
    [HttpGet("options")]
    [RequirePermission(Permissions.UserView)]
    public async Task<ActionResult<UserFormOptions>> Options(CancellationToken cancellationToken)
    {
        var departments = await db.Set<Department>().AsNoTracking()
            .OrderBy(d => d.Name)
            .Select(d => new DepartmentOption(d.Id, d.Code, d.Name))
            .ToListAsync(cancellationToken);
        var roles = await db.Set<Role>().AsNoTracking()
            .OrderBy(r => r.Name)
            .Select(r => new RoleOption(r.Id, r.Code, r.Name))
            .ToListAsync(cancellationToken);
        return new UserFormOptions(departments, roles);
    }

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.UserView)]
    public async Task<ActionResult<UserDetails>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var user = await Read(id, cancellationToken);
        return user is null ? NotFoundProblem() : user;
    }

    [HttpPost]
    [RequirePermission(Permissions.UserManage)]
    public async Task<ActionResult<UserDetails>> Create(CreateUserInput input, CancellationToken cancellationToken)
    {
        var result = await manageUsers.Create(input, cancellationToken);
        if (result.Errors is not null)
            return ValidationProblem(result.Errors);
        if (result.Conflict is not null)
            return ConflictProblem(result.Conflict);

        var created = await Read(result.Id!.Value, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.UserManage)]
    public async Task<ActionResult<UserDetails>> Update(Guid id, UpdateUserInput input,
        CancellationToken cancellationToken)
    {
        return await ToDetails(id, await manageUsers.Update(id, input, cancellationToken), cancellationToken);
    }

    [HttpGet("{id:guid}/lock-precheck")]
    [RequirePermission(Permissions.UserManage)]
    public async Task<ActionResult<LockImpact>> LockPrecheck(Guid id, CancellationToken cancellationToken)
    {
        var impact = await manageUsers.LockPrecheck(id, cancellationToken);
        return impact is null ? NotFoundProblem() : impact;
    }

    [HttpPost("{id:guid}/lock")]
    [RequirePermission(Permissions.UserManage)]
    public async Task<ActionResult<UserDetails>> Lock(Guid id, LockUserInput input, CancellationToken cancellationToken) =>
        await ToDetails(id, await manageUsers.Lock(id, input, cancellationToken), cancellationToken);

    [HttpPost("{id:guid}/unlock")]
    [RequirePermission(Permissions.UserManage)]
    public async Task<ActionResult<UserDetails>> Unlock(Guid id, LockUserInput input, CancellationToken cancellationToken) =>
        await ToDetails(id, await manageUsers.Unlock(id, input, cancellationToken), cancellationToken);

    /// <summary>UC-23: trả mật khẩu tạm đúng một lần (ADR 0011), không cho cache.</summary>
    [HttpPost("{id:guid}/reset-password")]
    [RequirePermission(Permissions.UserManage)]
    public async Task<ActionResult> ResetPassword(Guid id, CancellationToken cancellationToken)
    {
        var result = await manageUsers.ResetPassword(id, cancellationToken);
        if (result.NotFound)
            return NotFoundProblem();
        if (result.Conflict is not null)
            return ConflictProblem(result.Conflict);

        Response.Headers.CacheControl = "no-store";
        return Ok(new { temporaryPassword = result.TemporaryPassword });
    }

    /// <summary>UC-08 A3.4: từ chối xóa cứng để bảo toàn Nhật ký thao tác; dùng Khóa tài khoản (UC-22).</summary>
    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.UserManage)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        if (!await db.Set<User>().AnyAsync(u => u.Id == id, cancellationToken))
            return NotFoundProblem();

        return Conflict(new
        {
            status = 409,
            title = "Không được xóa người dùng để bảo đảm nhật ký truy vết (Audit Log). Vui lòng sử dụng chức năng Khóa tài khoản.",
            code = "user.delete_not_allowed"
        });
    }

    private async Task<ActionResult<UserDetails>> ToDetails(Guid id, SaveUserResult result,
        CancellationToken cancellationToken)
    {
        if (result.NotFound)
            return NotFoundProblem();
        if (result.Errors is not null)
            return ValidationProblem(result.Errors);
        if (result.Conflict is not null)
            return ConflictProblem(result.Conflict, result.AffectedApprovals);

        return (await Read(id, cancellationToken))!;
    }

    private Task<UserDetails?> Read(Guid id, CancellationToken cancellationToken) =>
        db.Set<User>().AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new UserDetails(u.Id, u.FullName, u.Email, u.Username, u.Phone, u.Status!, u.JobTitle,
                u.DepartmentId, u.Department.Name, u.RoleId, u.Role.Code, u.Role.Name, u.MustChangePassword,
                u.CreatedAt, u.UpdatedAt))
            .SingleOrDefaultAsync(cancellationToken);

    private BadRequestObjectResult ValidationProblem(Dictionary<string, string[]> errors) =>
        BadRequest(new
        {
            status = 400,
            title = "Thông tin người dùng không hợp lệ",
            code = "user.validation_failed",
            errors
        });

    private ConflictObjectResult ConflictProblem(string code, object? affected = null) => Conflict(new
    {
        status = 409,
        title = code switch
        {
            "user.email_exists" => "Email đã được sử dụng",
            "user.username_exists" => "Tên đăng nhập đã tồn tại",
            "user.last_admin" => "Không được đổi vai trò hoặc khóa người quản trị cuối cùng",
            "user.self_lock" => "Không thể tự khóa tài khoản của chính mình",
            "user.already_locked" => "Tài khoản đã bị khóa",
            "user.not_locked" => "Tài khoản không ở trạng thái bị khóa",
            "user.locked" => "Tài khoản đang bị khóa, hãy mở khóa trước khi đặt lại mật khẩu",
            "user.self_reset" => "Dùng chức năng Đổi mật khẩu để đổi mật khẩu của chính mình",
            "user.last_approver" => "Người dùng là Người duyệt hợp lệ cuối cùng của Hồ sơ đang chờ duyệt",
            _ => "Không thể lưu người dùng"
        },
        code,
        affected
    });

    private NotFoundObjectResult NotFoundProblem() =>
        NotFound(new { status = 404, title = "Không tìm thấy người dùng", code = "user.not_found" });
}
