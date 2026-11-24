using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace Qtkd.Api.Customers;

/// <summary>
/// Quy tắc chuẩn hóa và kiểm tra thông tin Khách hàng. Mã số thuế, số điện thoại, email dùng chung cho
/// tạo/sửa Khách hàng (UC-01, UC-11) và Yêu cầu đăng ký sử dụng dịch vụ (UC-51), để các nơi không lệch nhau.
/// </summary>
public static class CustomerInputRules
{
    public const string TaxCodeMessage = "Mã số thuế phải có 10 số hoặc 10 số-3 số, hậu tố từ 001 đến 999.";
    public const string PhoneMessage = "Số điện thoại chỉ gồm chữ số, có thể có tiền tố +, khoảng trắng hoặc dấu gạch nối.";
    public const string EmailMessage = "Email không đúng định dạng.";

    // Độ dài tối đa của từng trường, tính sau khi chuẩn hóa. Tên doanh nghiệp, người liên hệ, email
    // cùng giới hạn với bảng customer_accounts. Hiện chỉ áp dụng cho trang đăng ký công khai (UC-51).
    public const int CompanyNameMaxLength = 255;
    public const int AddressMaxLength = 500;
    public const int RepresentativeMaxLength = 150;
    public const int ContactNameMaxLength = 150;
    public const int PhoneMaxLength = 20;
    public const int EmailMaxLength = 255;
    public const int ServiceNeedsMaxLength = 2000;

    public static string TooLongMessage(string label, int maxLength) => $"{label} tối đa {maxLength} ký tự.";

    public static CreateCustomerInput Normalize(CreateCustomerInput input) => input with
    {
        Name = input.Name?.Trim(),
        TaxCode = NormalizeTaxCode(input.TaxCode),
        Address = input.Address?.Trim(),
        Representative = input.Representative?.Trim(),
        Position = Optional(input.Position),
        ContactPerson = input.ContactPerson?.Trim(),
        Phone = NormalizePhone(input.Phone),
        Email = Optional(input.Email)
    };

    public static Dictionary<string, string[]> Validate(CreateCustomerInput input)
    {
        var errors = new Dictionary<string, string[]>();
        Require("name", input.Name, "Vui lòng nhập tên khách hàng.");
        Require("taxCode", input.TaxCode, "Vui lòng nhập mã số thuế.");
        Require("address", input.Address, "Vui lòng nhập địa chỉ.");
        Require("representative", input.Representative, "Vui lòng nhập người đại diện.");
        Require("contactPerson", input.ContactPerson, "Vui lòng nhập người liên hệ.");
        Require("phone", input.Phone, "Vui lòng nhập số điện thoại.");
        if (!errors.ContainsKey("taxCode") && !IsValidTaxCode(input.TaxCode!))
            errors["taxCode"] = [TaxCodeMessage];
        if (!errors.ContainsKey("phone") && !IsValidPhone(input.Phone!))
            errors["phone"] = [PhoneMessage];
        if (input.Email is not null && !IsValidEmail(input.Email))
            errors["email"] = [EmailMessage];
        return errors;

        void Require(string field, string? value, string message)
        {
            if (string.IsNullOrWhiteSpace(value))
                errors[field] = [message];
        }
    }

    /// <summary>Bỏ khoảng trắng hai đầu; mã 13 chữ số viết liền được chèn dấu "-" sau 10 số đầu.</summary>
    public static string NormalizeTaxCode(string? value)
    {
        var taxCode = value?.Trim() ?? "";
        return taxCode.Length == 13 && taxCode.All(char.IsAsciiDigit) ? taxCode.Insert(10, "-") : taxCode;
    }

    public static bool IsValidTaxCode(string normalized) =>
        Regex.IsMatch(normalized, @"\A[0-9]{10}(-[0-9]{3})?\z") && !normalized.EndsWith("-000", StringComparison.Ordinal);

    /// <summary>Bỏ khoảng trắng và dấu gạch nối, giữ số 0 đầu và tiền tố +.</summary>
    public static string NormalizePhone(string? value) => Regex.Replace(value ?? "", @"[\s-]", "");

    public static bool IsValidPhone(string normalized) => Regex.IsMatch(normalized, @"\A\+?[0-9]+\z");

    public static bool IsValidEmail(string value) => new EmailAddressAttribute().IsValid(value);

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
