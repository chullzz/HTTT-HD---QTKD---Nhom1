using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Identity;

public record CreateUserInput(string? FullName, string? Email, string? Username, string? Phone,
    Guid? DepartmentId, Guid? RoleId, string? JobTitle);

public record UpdateUserInput(string? FullName, string? Email, string? Phone,
    Guid? DepartmentId, Guid? RoleId, string? JobTitle);

/// <summary>Kết quả tạo/cập nhật Người dùng: <c>Id</c> khi thành công, còn lại là lỗi theo ô hoặc mã xung đột.</summary>
public record SaveUserResult(Guid? Id = null, Dictionary<string, string[]>? Errors = null,
    string? Conflict = null, bool NotFound = false);

/// <summary>
/// Tạo và cập nhật Người dùng nội bộ (UC-08, PB-08): mỗi Người dùng thuộc đúng một Phòng ban và có đúng một
/// Vai trò; Email và Tên đăng nhập không trùng; không đổi Vai trò của người quản trị cuối cùng (UC-09 A6.2).
/// Mọi thay đổi ghi Nhật ký thao tác với giá trị trước/sau trong cùng transaction (UC-08 hậu điều kiện).
/// </summary>
public class ManageUsers(
    AppDbContext db,
    ICurrentUser currentUser,
    RolePermissionAccess rolePermissions,
    IHttpContextAccessor httpContextAccessor)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Regex UsernamePattern = new(@"\A[a-z0-9._-]{3,50}\z", RegexOptions.Compiled);
    private static readonly Regex EmailPattern = new(@"\A[^@\s]+@[^@\s]+\.[^@\s]+\z", RegexOptions.Compiled);
    private static readonly Regex PhonePattern = new(@"\A\+?[0-9]{9,15}\z", RegexOptions.Compiled);

    public async Task<SaveUserResult> Create(CreateUserInput input, CancellationToken cancellationToken)
    {
        var fullName = input.FullName?.Trim();
        var email = Normalize(input.Email);
        var username = Normalize(input.Username);
        var phone = NormalizePhone(input.Phone);
        var jobTitle = Optional(input.JobTitle);
        var errors = Validate(fullName, email, username, phone, input.DepartmentId, input.RoleId, jobTitle,
            usernameRequired: true);
        if (errors.Count > 0)
            return new(Errors: errors);

        await CheckReferences(input.DepartmentId, input.RoleId, errors, cancellationToken);
        if (errors.Count > 0)
            return new(Errors: errors);

        // Email và Tên đăng nhập lưu chữ thường nên chỉ cần so trùng một cách, không phân biệt hoa/thường.
        if (await db.Set<User>().AnyAsync(u => u.Email == email, cancellationToken))
            return new(Conflict: "user.email_exists");
        if (await db.Set<User>().AnyAsync(u => u.Username == username, cancellationToken))
            return new(Conflict: "user.username_exists");

        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = fullName!,
            Email = email!,
            Username = username,
            Phone = phone,
            JobTitle = jobTitle,
            DepartmentId = input.DepartmentId!.Value,
            RoleId = input.RoleId!.Value,
            Status = UserStatuses.Active,
            // UC-08: tài khoản mới tạo phải đổi mật khẩu ở lần đăng nhập đầu tiên.
            MustChangePassword = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Add(user);
        db.Add(Audit("CreateUser", user, statusBefore: null, new { after = Snapshot(user) }));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation } violation)
        {
            db.ChangeTracker.Clear();
            var conflictCode = violation.ConstraintName switch
            {
                "ix_users_username" => "user.username_exists",
                "ix_users_email" => "user.email_exists",
                _ => await db.Set<User>().AnyAsync(u => u.Username == username, cancellationToken)
                    ? "user.username_exists"
                    : "user.email_exists"
            };
            return new(Conflict: conflictCode);
        }

        return new(Id: user.Id);
    }

    public async Task<SaveUserResult> Update(Guid id, UpdateUserInput input, CancellationToken cancellationToken)
    {
        var fullName = input.FullName?.Trim();
        var email = Normalize(input.Email);
        var phone = NormalizePhone(input.Phone);
        var jobTitle = Optional(input.JobTitle);
        var errors = Validate(fullName, email, username: null, phone, input.DepartmentId, input.RoleId, jobTitle,
            usernameRequired: false);
        if (errors.Count > 0)
            return new(Errors: errors);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await rolePermissions.LockForEditAsync(cancellationToken);

        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
            return new(NotFound: true);

        await CheckReferences(input.DepartmentId, input.RoleId, errors, cancellationToken);
        if (errors.Count > 0)
            return new(Errors: errors);

        if (await db.Set<User>().AnyAsync(u => u.Email == email && u.Id != id, cancellationToken))
            return new(Conflict: "user.email_exists");

        var changingRole = user.RoleId != input.RoleId;
        if (changingRole && await IsLastAdministrator(user, cancellationToken))
            return new(Conflict: "user.last_admin");

        var hasChanges = !string.Equals(user.FullName, fullName, StringComparison.Ordinal)
            || !string.Equals(user.Email, email, StringComparison.Ordinal)
            || !string.Equals(user.Phone, phone, StringComparison.Ordinal)
            || !string.Equals(user.JobTitle, jobTitle, StringComparison.Ordinal)
            || user.DepartmentId != input.DepartmentId!.Value
            || user.RoleId != input.RoleId!.Value;

        if (!hasChanges)
            return new(user.Id);

        var before = Snapshot(user);
        var statusBefore = user.Status;
        user.FullName = fullName!;
        user.Email = email!;
        user.Phone = phone;
        user.JobTitle = jobTitle;
        user.DepartmentId = input.DepartmentId!.Value;
        user.RoleId = input.RoleId!.Value;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        db.Add(Audit("UpdateUser", user, statusBefore, new { before, after = Snapshot(user) }));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return new(Conflict: "user.email_exists");
        }

        return new(user.Id);
    }

    /// <summary>
    /// Người dùng đang giữ Vai trò quản trị và là người quản trị duy nhất còn hoạt động (UC-09 A6.2).
    /// Dùng chung định nghĩa với <see cref="RoleManagement"/> qua <see cref="RolePermissionAccess"/>.
    /// </summary>
    private async Task<bool> IsLastAdministrator(User user, CancellationToken cancellationToken)
    {
        var rolePermissionsList = await db.Set<Role>().AsNoTracking()
            .Where(r => r.Id == user.RoleId)
            .Select(r => r.Permissions)
            .SingleOrDefaultAsync(cancellationToken);
        if (!RolePermissionAccess.IsAdministrator(rolePermissionsList))
            return false;

        return !await rolePermissions.HasOtherAdministratorAsync(
            excludedUserId: user.Id,
            excludedRoleId: null,
            cancellationToken);
    }

    private async Task CheckReferences(Guid? departmentId, Guid? roleId, Dictionary<string, string[]> errors,
        CancellationToken cancellationToken)
    {
        if (!await db.Set<Department>().AnyAsync(d => d.Id == departmentId, cancellationToken))
            errors["departmentId"] = ["Phòng ban không hợp lệ."];
        if (!await db.Set<Role>().AnyAsync(r => r.Id == roleId, cancellationToken))
            errors["roleId"] = ["Vai trò không hợp lệ."];
    }

    private static Dictionary<string, string[]> Validate(string? fullName, string? email, string? username, string? phone,
        Guid? departmentId, Guid? roleId, string? jobTitle, bool usernameRequired)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(fullName))
            errors["fullName"] = ["Vui lòng nhập họ và tên."];
        else if (fullName.Length > 200)
            errors["fullName"] = ["Họ và tên tối đa 200 ký tự."];
        if (string.IsNullOrWhiteSpace(email))
            errors["email"] = ["Vui lòng nhập email."];
        else if (email.Length > 256)
            errors["email"] = ["Email tối đa 256 ký tự."];
        else if (!EmailPattern.IsMatch(email) || !new EmailAddressAttribute().IsValid(email))
            errors["email"] = ["Email không đúng định dạng."];
        if (usernameRequired && string.IsNullOrWhiteSpace(username))
            errors["username"] = ["Vui lòng nhập tên đăng nhập."];
        else if (username is not null && !UsernamePattern.IsMatch(username))
            errors["username"] = ["Tên đăng nhập 3-50 ký tự, chỉ gồm chữ thường, số, dấu chấm, gạch dưới hoặc gạch nối."];
        if (phone is not null && !PhonePattern.IsMatch(phone))
            errors["phone"] = ["Số điện thoại gồm 9-15 chữ số, có thể có tiền tố +."];
        if (departmentId is null)
            errors["departmentId"] = ["Vui lòng chọn phòng ban."];
        if (roleId is null)
            errors["roleId"] = ["Vui lòng chọn vai trò."];
        if (jobTitle is not null && jobTitle.Length > 50)
            errors["jobTitle"] = ["Chức danh tối đa 50 ký tự."];
        return errors;
    }

    private SystemAuditLog Audit(string action, User user, string? statusBefore, object changes) => new()
    {
        Id = Guid.NewGuid(),
        UserId = currentUser.Id,
        Action = action,
        EntityType = "User",
        EntityId = user.Id,
        EntityCode = user.Username ?? user.Email,
        StatusBefore = statusBefore,
        StatusAfter = user.Status,
        ChangesJson = JsonSerializer.Serialize(changes, JsonOptions),
        IpAddress = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString(),
        CreatedAt = DateTimeOffset.UtcNow
    };

    private static object Snapshot(User user) => new
    {
        user.FullName,
        user.Email,
        user.Username,
        user.Phone,
        user.JobTitle,
        user.DepartmentId,
        user.RoleId,
        user.Status
    };

    /// <summary>Email và Tên đăng nhập lưu chữ thường để so trùng không phân biệt hoa/thường.</summary>
    private static string? Normalize(string? value) => Optional(value)?.ToLowerInvariant();

    private static string? NormalizePhone(string? value)
    {
        var phone = Optional(value);
        return phone is null ? null : Regex.Replace(phone, @"[\s.-]", "");
    }

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
