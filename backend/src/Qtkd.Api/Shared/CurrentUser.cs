using System.Security.Claims;
using Qtkd.Api.Identity;

namespace Qtkd.Api.Shared;

/// <summary>
/// Người dùng đang gọi API. Đây là chỗ DUY NHẤT code nghiệp vụ hỏi "ai đang thao tác":
/// Dữ liệu đến từ token JWT của đăng nhập thật (TASK-24); code nghiệp vụ chỉ biết ICurrentUser.
/// </summary>
public interface ICurrentUser
{
    Guid Id { get; }

    string FullName { get; }

    string DepartmentCode { get; }

    string RoleCode { get; }

    IReadOnlyList<string> PermissionCodes { get; }

    bool HasPermission(string code) => PermissionCodes.Contains(code);
}

/// <summary>Tên các claim mà token đăng nhập phải điền.</summary>
public static class AppClaimTypes
{
    public const string UserId = ClaimTypes.NameIdentifier;
    public const string FullName = ClaimTypes.Name;
    public const string DepartmentCode = "department";
    public const string RoleCode = ClaimTypes.Role;
    public const string UserType = "userType";
    public const string Username = "username";
    public const string Permissions = "permissions";
}

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal Principal =>
        accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user
            ? user
            : throw new InvalidOperationException("Không có người dùng đã xác thực trong request hiện tại.");

    public Guid Id => Guid.Parse(Get(AppClaimTypes.UserId, "sub"));

    public string FullName => Get(AppClaimTypes.FullName, "name");

    public string DepartmentCode => Get(AppClaimTypes.DepartmentCode);

    public string RoleCode => Get(AppClaimTypes.RoleCode, "role");

    public IReadOnlyList<string> PermissionCodes { get; } = Permissions.Read(
        accessor.HttpContext?.User.FindFirstValue(AppClaimTypes.Permissions));

    private string Get(string claimType, string? fallbackType = null) =>
        Principal.FindFirstValue(claimType)
        ?? (fallbackType != null ? Principal.FindFirstValue(fallbackType) : null)
        ?? throw new InvalidOperationException($"Thiếu claim '{claimType}'.");
}
