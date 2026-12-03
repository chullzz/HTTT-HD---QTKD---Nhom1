using System.Security.Claims;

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

    /// <summary>Phiên đăng nhập đã xác thực của request hiện tại (claim <c>sessionId</c>).</summary>
    Guid? SessionId { get; }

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
    public const string SessionId = "sessionId";

    /// <summary>Id Tài khoản khách hàng trong token của Cổng khách hàng (TASK-24.1).</summary>
    public const string CustomerAccountId = "customerAccountId";

    /// <summary>Mã Khách hàng đã liên kết 1:1; không có claim này khi tài khoản chưa liên kết.</summary>
    public const string CustomerId = "customerId";

    /// <summary>Email đăng nhập của Tài khoản khách hàng.</summary>
    public const string Email = "email";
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

    public IReadOnlyList<string> PermissionCodes => PermissionClaim.Read(Principal);

    public Guid? SessionId =>
        Guid.TryParse(Principal.FindFirstValue(AppClaimTypes.SessionId), out var sessionId)
            ? sessionId
            : null;

    private string Get(string claimType, string? fallbackType = null) =>
        Principal.FindFirstValue(claimType)
        ?? (fallbackType != null ? Principal.FindFirstValue(fallbackType) : null)
        ?? throw new InvalidOperationException($"Thiếu claim '{claimType}'.");
}
