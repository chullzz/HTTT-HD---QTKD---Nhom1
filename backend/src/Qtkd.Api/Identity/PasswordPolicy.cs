namespace Qtkd.Api.Identity;

/// <summary>
/// Chính sách độ mạnh mật khẩu của tài khoản nội bộ (UC-24). Mức tối thiểu áp dụng cho
/// mật khẩu mới khi Người dùng tự đổi mật khẩu; mật khẩu mẫu <c>Admin@123</c> cũng đạt mức này.
/// </summary>
public static class PasswordPolicy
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
