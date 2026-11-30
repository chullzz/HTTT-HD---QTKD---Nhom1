namespace Qtkd.Api.CustomerPortal;

/// <summary>Trạng thái Tài khoản khách hàng (cột <c>customer_accounts.status</c>).</summary>
public static class CustomerAccountStatuses
{
    /// <summary>Vừa tự đăng ký, chưa bấm đường dẫn trong email kích hoạt (UC-07.1).</summary>
    public const string PendingVerification = "PendingVerification";

    /// <summary>Đã kích hoạt email: được đăng nhập Cổng khách hàng.</summary>
    public const string Active = "Active";

    /// <summary>Bị khóa: không đăng nhập được cho tới khi được mở khóa.</summary>
    public const string Locked = "Locked";

    public static bool IsLocked(string? status) =>
        string.Equals(status, Locked, StringComparison.OrdinalIgnoreCase);

    /// <summary>Chỉ Tài khoản khách hàng đang Hoạt động mới được đăng nhập và duy trì phiên.</summary>
    public static bool IsActive(string? status) =>
        string.Equals(status, Active, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Chính sách mật khẩu của Cổng khách hàng. UC-07.1 ghi "chính sách mật khẩu tự quy định";
/// quy tắc dưới đây là mức tối thiểu dùng chung cho đăng ký và đổi mật khẩu.
/// </summary>
public static class CustomerPasswordPolicy
{
    public const int MinimumLength = 8;
    public const int MaximumLength = 100;

    public const string Message =
        "Mật khẩu phải có ít nhất 8 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt.";

    public static bool IsValid(string? password)
    {
        if (string.IsNullOrEmpty(password)
            || password.Length < MinimumLength
            || password.Length > MaximumLength)
        {
            return false;
        }

        return password.Any(char.IsUpper)
            && password.Any(char.IsLower)
            && password.Any(char.IsDigit)
            && password.Any(character => !char.IsLetterOrDigit(character));
    }
}

/// <summary>Thời hạn đường dẫn kích hoạt gửi qua email (UC-07.1: 24 giờ).</summary>
public static class CustomerActivationPolicy
{
    public const int LifetimeHours = 24;
}
