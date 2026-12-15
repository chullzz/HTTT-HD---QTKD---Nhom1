using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Customers;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Contracts;

/// <summary>
/// Điều kiện Gửi duyệt Phụ lục (TASK-58.1, UC-03): nội dung theo UC-25 bước 5 kiểm lại trên dữ liệu đã lưu,
/// cộng CTR-02 vì Phụ lục là Hợp đồng con (ADR 0014): có tệp đính kèm, Khách hàng đang hoạt động.
/// Hợp đồng gốc còn Đã duyệt/Hiệu lực do bên gọi kiểm trước.
/// </summary>
public static class AddendumSubmissionValidator
{
    public static async Task<Dictionary<string, string[]>> ValidateAsync(
        AppDbContext db,
        Contract addendum,
        Contract parent,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        var changeTypes = addendum.ChangeTypes is null
            ? []
            : JsonSerializer.Deserialize<List<string>>(addendum.ChangeTypes) ?? [];
        var effectiveDate = AddendumRules.ToDate(addendum.EffectiveDate);
        var newEndDate = AddendumRules.ToDate(addendum.ExpiryDate);
        AddendumRules.ValidateTerms(parent, changeTypes, effectiveDate, newEndDate, errors);

        if (string.IsNullOrWhiteSpace(addendum.ServiceTerms))
        {
            errors["content"] = ["Vui lòng nhập nội dung thay đổi."];
        }

        if (effectiveDate is null)
        {
            errors["effectiveDate"] = ["Vui lòng nhập ngày hiệu lực."];
        }

        if (changeTypes.Contains(AddendumRules.TermChange) && newEndDate is null)
        {
            errors["newEndDate"] = ["Vui lòng nhập ngày kết thúc mới."];
        }

        if (changeTypes.Contains(AddendumRules.PaymentTermsChange) && string.IsNullOrWhiteSpace(addendum.PaymentTerms))
        {
            errors["newPaymentTerms"] = ["Vui lòng nhập điều khoản thanh toán mới."];
        }

        if (StoredAttachments.FromJson(addendum.Attachments).Count == 0)
        {
            errors["files"] = ["Phụ lục phải có ít nhất một tệp đính kèm để gửi duyệt (CTR-02)."];
        }

        var customerStatus = await db.Set<Customer>()
            .AsNoTracking()
            .Where(c => c.Id == addendum.CustomerId)
            .Select(c => (CustomerStatus?)c.Status)
            .SingleOrDefaultAsync(cancellationToken);
        if (customerStatus is null)
        {
            errors["customerId"] = ["Khách hàng không tồn tại."];
        }
        else if (customerStatus != CustomerStatus.Active)
        {
            errors["customerId"] = ["Khách hàng đang tạm ngưng, không đủ điều kiện gửi duyệt phụ lục (CTR-02)."];
        }

        return errors;
    }
}
