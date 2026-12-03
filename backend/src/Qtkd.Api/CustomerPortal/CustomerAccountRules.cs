using Qtkd.Api.Customers;

namespace Qtkd.Api.CustomerPortal;

/// <summary>Dữ liệu form đăng ký Tài khoản khách hàng (UC-07.1 bước 2).</summary>
public record RegisterCustomerAccountInput(
    string? Email,
    string? Password,
    string? ConfirmPassword,
    string? CompanyName,
    string? TaxCode,
    string? Phone,
    string? ContactName);

/// <summary>
/// Chuẩn hóa và kiểm tra dữ liệu đăng ký. Dùng lại quy tắc Mã số thuế, số điện thoại, email của
/// <see cref="CustomerInputRules"/> để Cổng khách hàng và Khách hàng nội bộ không lệch nhau.
/// </summary>
public static class CustomerAccountRules
{
    public const string EmailRequiredMessage = "Vui lòng nhập email.";
    public const string PasswordRequiredMessage = "Vui lòng nhập mật khẩu.";
    public const string ConfirmPasswordRequiredMessage = "Vui lòng xác nhận mật khẩu.";
    public const string ConfirmPasswordMessage = "Mật khẩu xác nhận không khớp.";
    public const string CompanyNameRequiredMessage = "Vui lòng nhập tên công ty.";
    public const string ContactNameRequiredMessage = "Vui lòng nhập họ tên người liên hệ.";
    public const string TaxCodeRequiredMessage = "Vui lòng nhập mã số thuế.";
    public const string PhoneRequiredMessage = "Vui lòng nhập số điện thoại.";

    public static RegisterCustomerAccountInput Normalize(RegisterCustomerAccountInput input) => input with
    {
        Email = input.Email?.Trim().ToLowerInvariant(),
        CompanyName = input.CompanyName?.Trim(),
        TaxCode = CustomerInputRules.NormalizeTaxCode(input.TaxCode),
        Phone = CustomerInputRules.NormalizePhone(input.Phone),
        ContactName = input.ContactName?.Trim()
    };

    public static Dictionary<string, string[]> Validate(RegisterCustomerAccountInput input)
    {
        var errors = new Dictionary<string, string[]>();

        Require("email", input.Email, EmailRequiredMessage);
        Require("password", input.Password, PasswordRequiredMessage);
        Require("confirmPassword", input.ConfirmPassword, ConfirmPasswordRequiredMessage);
        Require("companyName", input.CompanyName, CompanyNameRequiredMessage);
        Require("taxCode", input.TaxCode, TaxCodeRequiredMessage);
        Require("phone", input.Phone, PhoneRequiredMessage);
        Require("contactName", input.ContactName, ContactNameRequiredMessage);

        if (!errors.ContainsKey("email"))
        {
            if (input.Email!.Length > CustomerInputRules.EmailMaxLength)
                errors["email"] = [CustomerInputRules.TooLongMessage("Email", CustomerInputRules.EmailMaxLength)];
            else if (!CustomerInputRules.IsValidEmail(input.Email))
                errors["email"] = [CustomerInputRules.EmailMessage];
        }

        if (!errors.ContainsKey("password") && !CustomerPasswordPolicy.IsValid(input.Password))
            errors["password"] = [CustomerPasswordPolicy.Message];

        if (!errors.ContainsKey("confirmPassword") && input.Password != input.ConfirmPassword)
            errors["confirmPassword"] = [ConfirmPasswordMessage];

        if (!errors.ContainsKey("companyName") && input.CompanyName!.Length > CustomerInputRules.CompanyNameMaxLength)
            errors["companyName"] = [CustomerInputRules.TooLongMessage("Tên công ty", CustomerInputRules.CompanyNameMaxLength)];

        if (!errors.ContainsKey("taxCode") && !CustomerInputRules.IsValidTaxCode(input.TaxCode!))
            errors["taxCode"] = [CustomerInputRules.TaxCodeMessage];

        if (!errors.ContainsKey("phone"))
        {
            if (input.Phone!.Length > CustomerInputRules.PhoneMaxLength)
                errors["phone"] = [CustomerInputRules.TooLongMessage("Số điện thoại", CustomerInputRules.PhoneMaxLength)];
            else if (!CustomerInputRules.IsValidPhone(input.Phone))
                errors["phone"] = [CustomerInputRules.PhoneMessage];
        }

        if (!errors.ContainsKey("contactName") && input.ContactName!.Length > CustomerInputRules.ContactNameMaxLength)
            errors["contactName"] = [CustomerInputRules.TooLongMessage("Họ tên người liên hệ", CustomerInputRules.ContactNameMaxLength)];

        return errors;

        void Require(string field, string? value, string message)
        {
            if (string.IsNullOrWhiteSpace(value))
                errors[field] = [message];
        }
    }
}
