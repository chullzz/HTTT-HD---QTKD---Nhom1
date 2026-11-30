using System.Globalization;

namespace Qtkd.Api.Identity;

/// <summary>
/// Chính sách độ mạnh mật khẩu của tài khoản nội bộ (UC-24). Mức tối thiểu áp dụng cho
/// mật khẩu mới khi Người dùng tự đổi mật khẩu; mật khẩu mẫu <c>Admin@123</c> cũng đạt mức này.
/// Phân loại ký tự dùng đúng nhóm Unicode (Lu/Ll/Nd, còn lại là ký tự đặc biệt) để giao diện
/// kiểm tra bằng biểu thức chính quy <c>\p{Lu}/\p{Ll}/\p{Nd}</c> cho ra cùng kết quả.
/// </summary>
public static class PasswordPolicy
{
    public const int MinimumLength = 8;
    public const int MaximumLength = 100;

    public const string Message =
        "Mật khẩu phải có từ 8 đến 100 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt.";

    public static bool IsValid(string? password)
    {
        if (string.IsNullOrEmpty(password)
            || password.Length < MinimumLength
            || password.Length > MaximumLength)
        {
            return false;
        }

        var hasUpper = false;
        var hasLower = false;
        var hasDigit = false;
        var hasSpecial = false;

        foreach (var character in password)
        {
            switch (char.GetUnicodeCategory(character))
            {
                case UnicodeCategory.UppercaseLetter:
                    hasUpper = true;
                    break;
                case UnicodeCategory.LowercaseLetter:
                    hasLower = true;
                    break;
                case UnicodeCategory.DecimalDigitNumber:
                    hasDigit = true;
                    break;
                case UnicodeCategory.TitlecaseLetter:
                case UnicodeCategory.ModifierLetter:
                case UnicodeCategory.OtherLetter:
                    // Vẫn là chữ cái nên không tính là ký tự đặc biệt.
                    break;
                default:
                    hasSpecial = true;
                    break;
            }
        }

        return hasUpper && hasLower && hasDigit && hasSpecial;
    }
}
