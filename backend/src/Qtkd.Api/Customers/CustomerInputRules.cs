using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace Qtkd.Api.Customers;

public static class CustomerInputRules
{
    public static CreateCustomerInput Normalize(CreateCustomerInput input)
    {
        var taxCode = input.TaxCode?.Trim() ?? "";
        if (taxCode.Length == 13 && taxCode.All(char.IsAsciiDigit))
            taxCode = taxCode.Insert(10, "-");
        input = input with
        {
            Name = input.Name?.Trim(),
            TaxCode = taxCode,
            Address = input.Address?.Trim(),
            Representative = input.Representative?.Trim(),
            Position = Optional(input.Position),
            ContactPerson = input.ContactPerson?.Trim(),
            Phone = Regex.Replace(input.Phone ?? "", @"[\s-]", ""),
            Email = Optional(input.Email)
        };
        return input;
    }

    public static Dictionary<string, string[]> Validate(CreateCustomerInput input)
    {
        var errors = new Dictionary<string, string[]>();
        Require("name", input.Name, "Vui lòng nhập tên khách hàng.");
        Require("taxCode", input.TaxCode, "Vui lòng nhập mã số thuế.");
        Require("address", input.Address, "Vui lòng nhập địa chỉ.");
        Require("representative", input.Representative, "Vui lòng nhập người đại diện.");
        Require("contactPerson", input.ContactPerson, "Vui lòng nhập người liên hệ.");
        Require("phone", input.Phone, "Vui lòng nhập số điện thoại.");
        if (!errors.ContainsKey("taxCode") &&
            (!Regex.IsMatch(input.TaxCode!, @"\A[0-9]{10}(-[0-9]{3})?\z") || input.TaxCode!.EndsWith("-000", StringComparison.Ordinal)))
            errors["taxCode"] = ["Mã số thuế phải có 10 số hoặc 10 số-3 số, hậu tố từ 001 đến 999."];
        if (!errors.ContainsKey("phone") && !Regex.IsMatch(input.Phone!, @"\A\+?[0-9]+\z"))
            errors["phone"] = ["Số điện thoại chỉ gồm chữ số, có thể có tiền tố +, khoảng trắng hoặc dấu gạch nối."];
        if (input.Email is not null && !new EmailAddressAttribute().IsValid(input.Email))
            errors["email"] = ["Email không đúng định dạng."];
        return errors;

        void Require(string field, string? value, string message)
        {
            if (string.IsNullOrWhiteSpace(value))
                errors[field] = [message];
        }
    }

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
