using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Customers;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Contracts;

public static class ContractSubmissionValidator
{
    public static async Task<Dictionary<string, string[]>> ValidateAsync(
        AppDbContext db,
        Contract contract,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(contract.Name))
        {
            errors["name"] = ["Vui lòng nhập tên hợp đồng."];
        }
        else if (contract.Name.Length > ContractRules.MaxNameLength)
        {
            errors["name"] = [$"Tên hợp đồng tối đa {ContractRules.MaxNameLength} ký tự."];
        }

        var customer = await db.Set<Customer>()
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == contract.CustomerId, cancellationToken);
        if (customer is null)
        {
            errors["customerId"] = ["Khách hàng không tồn tại."];
        }
        else if (customer.Status != CustomerStatus.Active)
        {
            errors["customerId"] = ["Khách hàng đang tạm ngưng, không đủ điều kiện gửi duyệt hợp đồng."]; // CTR-02
        }

        if (contract.EffectiveDate is null)
        {
            errors["startDate"] = ["Vui lòng nhập ngày bắt đầu hiệu lực."];
        }
        if (contract.ExpiryDate is null)
        {
            errors["endDate"] = ["Vui lòng nhập ngày kết thúc hiệu lực."];
        }
        if (contract.EffectiveDate is not null
            && contract.ExpiryDate is not null
            && contract.EffectiveDate > contract.ExpiryDate)
        {
            errors["startDate"] = ["Ngày bắt đầu phải trước hoặc trùng ngày kết thúc."];
        }

        if (contract.ContractValue is null || contract.ContractValue <= 0)
        {
            errors["value"] = ["Giá trị hợp đồng phải lớn hơn 0."];
        }

        if (string.IsNullOrWhiteSpace(contract.Currency) || !ContractRules.Currencies.Contains(contract.Currency))
        {
            errors["currency"] = ["Vui lòng chọn đơn vị tiền tệ hợp lệ."];
        }

        if (string.IsNullOrWhiteSpace(contract.PaymentTerms))
        {
            errors["paymentTerms"] = ["Vui lòng nhập điều khoản thanh toán."];
        }
        if (string.IsNullOrWhiteSpace(contract.ServiceTerms))
        {
            errors["serviceTerms"] = ["Vui lòng nhập điều khoản dịch vụ."];
        }

        if (StoredAttachments.FromJson(contract.Attachments).Count == 0)
        {
            errors["files"] = ["Hợp đồng phải có ít nhất một tệp đính kèm để gửi duyệt."]; // CTR-02
        }

        return errors;
    }
}
