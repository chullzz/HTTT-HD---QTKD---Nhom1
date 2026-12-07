using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Identity;

public record CreateUserInput(string? FullName, string? Email, string? Username, string? Phone,
    Guid? DepartmentId, Guid? RoleId, string? JobTitle);

public record UpdateUserInput(string? FullName, string? Email, string? Phone,
    Guid? DepartmentId, Guid? RoleId, string? JobTitle);

/// <summary>Kết quả tạo/cập nhật Người dùng: <c>Id</c> khi thành công, còn lại là lỗi theo ô hoặc mã xung đột.</summary>
public record SaveUserResult(Guid? Id = null, Dictionary<string, string[]>? Errors = null,
    string? Conflict = null, bool NotFound = false, AffectedApprovalDocument[]? AffectedApprovals = null,
    string? TemporaryPassword = null);

/// <summary>Lý do Khóa/Mở khóa tài khoản (UC-22), ghi vào Nhật ký thao tác.</summary>
public record LockUserInput(string? Reason);

/// <summary>Một Hồ sơ đang chờ duyệt bị ảnh hưởng khi Khóa; <c>DocumentCode</c> là null nếu không đọc được Hồ sơ.</summary>
public record LockImpactApproval(Guid ApprovalInstanceId, string DocumentType, string DocumentTypeName,
    Guid DocumentId, string? DocumentCode, string StepName, bool HasOtherApprover);

/// <summary>Ảnh hưởng của việc Khóa tài khoản: Hồ sơ đang chờ duyệt và Bước quy trình chỉ định đích danh (UC-22 A2).</summary>
public record LockImpact(LockImpactApproval[] PendingApprovals, string[] WorkflowSteps);

/// <summary>
/// Tạo và cập nhật Người dùng nội bộ (UC-08, PB-08): mỗi Người dùng thuộc đúng một Phòng ban và có đúng một
/// Vai trò; Email và Tên đăng nhập không trùng; không đổi Vai trò của người quản trị cuối cùng (UC-09 A6.2).
/// Mọi thay đổi ghi Nhật ký thao tác với giá trị trước/sau trong cùng transaction (UC-08 hậu điều kiện).
/// </summary>
public class ManageUsers(
    AppDbContext db,
    ICurrentUser currentUser,
    IPasswordHasher passwordHasher,
    ApprovalPermissionImpact approvalImpact,
    RolePermissionAccess rolePermissions,
    IEnumerable<IApprovalDocumentReader> documentReaders,
    IHttpContextAccessor httpContextAccessor)
{
    private const int ReasonMaxLength = 500;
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

    public async Task<LockImpact?> LockPrecheck(Guid id, CancellationToken cancellationToken)
    {
        if (!await db.Set<User>().AnyAsync(u => u.Id == id, cancellationToken))
            return null;

        var pending = await approvalImpact.FindForUserAsync(id, cancellationToken);
        var steps = await db.Set<WorkflowStep>().AsNoTracking()
            .Where(s => s.ApproverUserId == id && s.WorkflowDefinition.Status == WorkflowDefinitionStatus.Active)
            .OrderBy(s => s.Name)
            .Select(s => s.Name)
            .ToArrayAsync(cancellationToken);
        return new LockImpact(await WithDocumentCodes(pending, cancellationToken), steps);
    }

    /// <summary>Gắn mã Hồ sơ và tên Loại hồ sơ, cùng cách nhóm theo Loại hồ sơ như <see cref="ApprovalQueryService"/>.</summary>
    private async Task<LockImpactApproval[]> WithDocumentCodes(AffectedApprovalDocument[] pending,
        CancellationToken cancellationToken)
    {
        var items = new List<LockImpactApproval>();
        foreach (var group in pending.GroupBy(document => document.DocumentType))
        {
            var reader = documentReaders.FirstOrDefault(r => r.DocumentType == group.Key);
            var summaries = reader is null
                ? null
                : await reader.GetSummariesAsync(group.Select(d => d.DocumentId).ToList(), cancellationToken);
            items.AddRange(group.Select(document => new LockImpactApproval(
                document.ApprovalInstanceId, document.DocumentType, reader?.DocumentTypeName ?? document.DocumentType,
                document.DocumentId, summaries?.GetValueOrDefault(document.DocumentId)?.Code, document.StepName,
                document.HasOtherApprover)));
        }

        return items.OrderBy(item => item.ApprovalInstanceId).ToArray();
    }

    /// <summary>
    /// UC-22: khóa tài khoản và thu hồi mọi Phiên đăng nhập trong cùng transaction. Chặn tự khóa, khóa người
    /// quản trị cuối cùng và Người duyệt hợp lệ cuối cùng của Hồ sơ đang chờ duyệt.
    /// </summary>
    public async Task<SaveUserResult> Lock(Guid id, LockUserInput input, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await rolePermissions.LockForEditAsync(cancellationToken);
        await db.LockUserRowAsync(id, cancellationToken);

        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
            return new(NotFound: true);
        var (reason, errors) = ValidateReason(input.Reason);
        if (errors is not null)
            return new(Errors: errors);
        if (user.Id == currentUser.Id)
            return new(Conflict: "user.self_lock");
        if (UserStatuses.IsLocked(user.Status))
            return new(Conflict: "user.already_locked");
        if (await IsLastAdministrator(user, cancellationToken))
            return new(Conflict: "user.last_admin");

        var pending = await approvalImpact.FindForUserAsync(id, cancellationToken);
        if (pending.Any(document => !document.HasOtherApprover))
            return new(Conflict: "user.last_approver", AffectedApprovals: pending);

        var statusBefore = user.Status;
        user.Status = UserStatuses.Locked;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await RevokeSessions(id, cancellationToken);
        db.Add(Audit("LockUser", user, statusBefore, new { user.Status }, reason));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(user.Id);
    }

    /// <summary>UC-22: mở khóa, xóa bộ đếm đăng nhập sai. Phiên cũ đã bị thu hồi lúc khóa nên không sống lại.</summary>
    public async Task<SaveUserResult> Unlock(Guid id, LockUserInput input, CancellationToken cancellationToken)
    {
        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
            return new(NotFound: true);
        var (reason, errors) = ValidateReason(input.Reason);
        if (errors is not null)
            return new(Errors: errors);
        if (!UserStatuses.IsLocked(user.Status))
            return new(Conflict: "user.not_locked");

        var statusBefore = user.Status;
        user.Status = UserStatuses.Active;
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        db.Add(Audit("UnlockUser", user, statusBefore, new { user.Status }, reason));
        await db.SaveChangesAsync(cancellationToken);
        return new(user.Id);
    }

    /// <summary>
    /// UC-23: đặt mật khẩu tạm, bắt buộc đổi ở lần đăng nhập kế tiếp, thu hồi mọi Phiên. Mật khẩu tạm chỉ trả
    /// về một lần cho Quản trị hệ thống (ADR 0011); không ghi vào Nhật ký thao tác.
    /// </summary>
    public async Task<SaveUserResult> ResetPassword(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUserRowAsync(id, cancellationToken);
        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
            return new(NotFound: true);
        if (user.Id == currentUser.Id)
            return new(Conflict: "user.self_reset");
        if (UserStatuses.IsLocked(user.Status))
            return new(Conflict: "user.locked");

        var temporaryPassword = GenerateTemporaryPassword();
        user.PasswordHash = passwordHasher.HashPassword(temporaryPassword);
        user.MustChangePassword = true;
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await RevokeSessions(id, cancellationToken);
        db.Add(Audit("ResetPassword", user, user.Status, new { MustChangePassword = true }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(user.Id, TemporaryPassword: temporaryPassword);
    }

    private Task RevokeSessions(Guid userId, CancellationToken cancellationToken) =>
        db.Set<UserSession>()
            .Where(s => s.UserId == userId && s.UserType == UserTypes.InternalUser && !s.IsRevoked)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsRevoked, true), cancellationToken);

    private static (string? Reason, Dictionary<string, string[]>? Errors) ValidateReason(string? reason)
    {
        reason = Optional(reason);
        if (reason is null)
            return (null, new() { ["reason"] = ["Vui lòng nhập lý do."] });
        if (reason.Length > ReasonMaxLength)
            return (null, new() { ["reason"] = [$"Lý do tối đa {ReasonMaxLength} ký tự."] });
        return (reason, null);
    }

    /// <summary>12 ký tự, mỗi nhóm (hoa, thường, số, đặc biệt) có ít nhất một ký tự, bỏ ký tự dễ nhầm.</summary>
    private static string GenerateTemporaryPassword()
    {
        string[] groups = ["ABCDEFGHJKLMNPQRSTUVWXYZ", "abcdefghijkmnpqrstuvwxyz", "23456789", "@#$%&*?"];
        var chars = groups.Select(group => group[RandomNumberGenerator.GetInt32(group.Length)]).ToList();
        var all = string.Concat(groups);
        while (chars.Count < 12)
            chars.Add(all[RandomNumberGenerator.GetInt32(all.Length)]);

        // Fisher-Yates để ký tự bắt buộc không luôn đứng đầu.
        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars.ToArray());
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

    private SystemAuditLog Audit(string action, User user, string? statusBefore, object changes, string? note = null) => new()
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
        Note = note,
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
