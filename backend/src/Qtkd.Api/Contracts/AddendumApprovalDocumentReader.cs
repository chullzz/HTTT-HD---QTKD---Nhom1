using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Contracts;

/// <summary>
/// Cho module Phê duyệt đọc Phụ lục (ADR 0005, TASK-58.1) để Người duyệt thấy Phụ lục trong Hồ sơ chờ xử lý.
/// Chỉ xem và theo dõi tiến độ: màn hình so sánh với Hợp đồng gốc và quyết định duyệt làm ở TASK-60.
/// </summary>
public sealed class AddendumApprovalDocumentReader(AppDbContext db) : IApprovalDocumentReader
{
    private static readonly Dictionary<string, string> ChangeTypeLabels = new()
    {
        ["UnitPrice"] = "Đơn giá",
        [AddendumRules.TermChange] = "Thời hạn",
        [AddendumRules.PaymentTermsChange] = "Điều khoản thanh toán",
        ["AddService"] = "Bổ sung dịch vụ",
    };

    public string DocumentType => ApprovalSeed.AddendumDocumentType;

    public string DocumentTypeName => "Phụ lục hợp đồng";

    public bool SupportsDecisions => false;

    public async Task<IReadOnlyDictionary<Guid, ApprovalDocumentSummary>> GetSummariesAsync(
        IReadOnlyCollection<Guid> documentIds,
        CancellationToken cancellationToken) =>
        await (
            from addendum in db.Set<Contract>().AsNoTracking()
            join customer in db.Set<Customer>() on addendum.CustomerId equals customer.Id
            where addendum.IsAddendum && documentIds.Contains(addendum.Id)
            select new ApprovalDocumentSummary(addendum.Id, addendum.Code, addendum.Name, customer.Name, customer.TaxCode))
            .ToDictionaryAsync(s => s.DocumentId, cancellationToken);

    public async Task<ApprovalDocumentContent?> GetContentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var row = await (
            from addendum in db.Set<Contract>().AsNoTracking()
            join parent in db.Set<Contract>() on addendum.ParentContractId equals parent.Id
            join customer in db.Set<Customer>() on addendum.CustomerId equals customer.Id
            join owner in db.Set<User>() on addendum.CreatedBy equals owner.Id
            where addendum.Id == documentId && addendum.IsAddendum
            select new
            {
                Addendum = addendum,
                ParentCode = parent.Code,
                ParentName = parent.Name,
                CustomerName = customer.Name,
                CustomerCode = customer.Code,
                CustomerTaxCode = customer.TaxCode,
                OwnerName = owner.FullName,
                OwnerDepartment = owner.Department.Name,
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var a = row.Addendum;
        var changeTypes = a.ChangeTypes is null ? [] : JsonSerializer.Deserialize<List<string>>(a.ChangeTypes) ?? [];
        var fields = new List<ApprovalDocumentField>
        {
            new("Hợp đồng gốc", $"{row.ParentCode} - {row.ParentName}"),
            new("Khách hàng", $"{row.CustomerName} ({row.CustomerCode})"),
            new("Mã số thuế", row.CustomerTaxCode),
            new("Loại thay đổi", string.Join(", ", changeTypes.Select(t => ChangeTypeLabels.GetValueOrDefault(t, t)))),
            new("Ngày hiệu lực", FormatDate(a.EffectiveDate)),
        };
        if (changeTypes.Contains(AddendumRules.TermChange))
        {
            fields.Add(new("Ngày kết thúc mới", FormatDate(a.ExpiryDate)));
        }

        if (changeTypes.Contains(AddendumRules.PaymentTermsChange))
        {
            fields.Add(new("Điều khoản thanh toán mới", a.PaymentTerms ?? "—"));
        }

        fields.Add(new("Nội dung thay đổi", a.ServiceTerms ?? "—"));
        fields.Add(new("Người phụ trách", $"{row.OwnerName} - {row.OwnerDepartment}"));

        return new ApprovalDocumentContent(a.Id, a.Code, a.Name, a.CreatedBy, fields, StoredAttachments.FromJson(a.Attachments));
    }

    /// <summary>Cùng quy tắc với xem chi tiết Phụ lục: người không được xem mọi Hợp đồng chỉ xem Phụ lục mình phụ trách.</summary>
    public bool CanView(ApprovalDocumentContent document, ICurrentUser user) =>
        user.HasPermission(Permissions.AmendmentView)
        && (user.HasPermission(Permissions.ContractViewAll) || document.OwnerId == user.Id);

    // Ngày lưu là 00:00 UTC của ngày người dùng chọn (ContractsController.ToUtcMidnight).
    private static string FormatDate(DateTimeOffset? date) =>
        date is { } d ? d.UtcDateTime.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "—";
}
