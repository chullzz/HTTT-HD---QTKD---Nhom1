namespace Qtkd.Api.Identity;

/// <summary>Chính sách khóa đăng nhập theo UC-07.2 (A3).</summary>
public static class AccountPolicy
{
    /// <summary>Số lần nhập sai mật khẩu liên tiếp thì tài khoản bị tạm khóa.</summary>
    public const int MaxFailedLogins = 5;

    /// <summary>Thời gian tạm khóa, tính bằng phút.</summary>
    public const int TemporaryLockMinutes = 15;
}

/// <summary>Trạng thái tài khoản dùng trong code (cột <c>users.status</c>).</summary>
public static class UserStatuses
{
    /// <summary>Đang hoạt động: giá trị mặc định của cột <c>users.status</c>.</summary>
    public const string Active = "Active";

    /// <summary>Bị Quản trị hệ thống khóa (UC-22): không đăng nhập được cho tới khi được mở khóa.</summary>
    public const string Locked = "Locked";

    public static bool IsLocked(string? status) =>
        string.Equals(status, Locked, StringComparison.OrdinalIgnoreCase);

    public static IQueryable<User> WithoutLockedAccounts(this IQueryable<User> users) =>
        users.Where(user => user.Status == null || user.Status.ToLower() != Locked.ToLowerInvariant());
}

/// <summary>Loại tài khoản trong Phiên đăng nhập (<c>user_sessions.user_type</c>).</summary>
public static class UserTypes
{
    /// <summary>Tài khoản nội bộ của Người dùng (bảng <c>users</c>).</summary>
    public const string InternalUser = "InternalUser";

    /// <summary>Tài khoản khách hàng của Cổng khách hàng (bảng <c>customer_accounts</c>).</summary>
    public const string CustomerPortal = "CustomerPortal";
}
