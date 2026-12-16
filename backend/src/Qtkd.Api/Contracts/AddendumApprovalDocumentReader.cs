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
/// Cho module Phê duyệt đọc Phụ lục (ADR 0005) để Người duyệt xem và quyết định (TASK-58.1, TASK-60).
/// Kèm so sánh song song với Hợp đồng gốc (UC-27 bước 2); Hợp đồng gốc chỉ được đọc, không đổi.
/// </summary>
public sealed class AddendumApprovalDocumentReader(AppDbContext db) : IApprovalDocumentReader
{
    private const string Unchanged = "Không đổi";

    private static readonly Dictionary<string, string> ChangeTypeLabels = new()
    {
        ["UnitPrice"] = "Đơn giá",
        [AddendumRules.TermChange] = "Thời hạn",
        [AddendumRules.PaymentTermsChange] = "Điều khoản thanh toán",
        ["AddService"] = "Bổ sung dịch vụ",
    };

    public string DocumentType => ApprovalSeed.AddendumDocumentType;

    public string DocumentTypeName => "Phụ lục hợp đồng";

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
                Parent = parent,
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
        var parentContract = row.Parent;
        var changeTypes = ParseChangeTypes(a.ChangeTypes);
        var fields = new List<ApprovalDocumentField>
        {
            new("Hợp đồng gốc", $"{parentContract.Code} - {parentContract.Name}"),
            new("Khách hàng", $"{row.CustomerName} ({row.CustomerCode})"),
            new("Mã số thuế", row.CustomerTaxCode),
            new("Loại thay đổi", DescribeChangeTypes(changeTypes)),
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

        var term = changeTypes.Contains(AddendumRules.TermChange);
        var paymentTerms = changeTypes.Contains(AddendumRules.PaymentTermsChange);
        // ADR 0014: đơn giá và dịch vụ đi qua phiên bản Bảng giá mới, nên ở đây chỉ so điều khoản dịch vụ.
        var services = changeTypes.Contains("UnitPrice") || changeTypes.Contains("AddService");
        var rows = new List<ApprovalComparisonRow>
        {
            new("Thời hạn",
                $"{FormatDate(parentContract.EffectiveDate)} – {FormatDate(parentContract.ExpiryDate)}",
                term ? $"{FormatDate(parentContract.EffectiveDate)} – {FormatDate(a.ExpiryDate)}" : Unchanged,
                term),
            new("Điều khoản thanh toán", parentContract.PaymentTerms ?? "—", paymentTerms ? a.PaymentTerms ?? "—" : Unchanged, paymentTerms),
            new("Đơn giá / Dịch vụ", parentContract.ServiceTerms ?? "—", services ? a.ServiceTerms ?? "—" : Unchanged, services),
            new("Ngày hiệu lực", "—", FormatDate(a.EffectiveDate), false),
        };

        // UC-27 bước 2: nội dung Hợp đồng gốc kèm các Phụ lục đã có hiệu lực.
        var activeAddenda = await db.Set<Contract>().AsNoTracking()
            .Where(c => c.IsAddendum && c.ParentContractId == parentContract.Id && c.Id != a.Id && c.Status == ContractStatus.Active)
            .OrderBy(c => c.EffectiveDate)
            .Select(c => new { c.Code, c.EffectiveDate, c.ChangeTypes })
            .ToListAsync(cancellationToken);
        var related = activeAddenda
            .Select(c => new ApprovalDocumentField(
                c.Code,
                $"Hiệu lực từ {FormatDate(c.EffectiveDate)} · {DescribeChangeTypes(ParseChangeTypes(c.ChangeTypes))}"))
            .ToList();

        var comparison = new ApprovalDocumentComparison($"Hợp đồng gốc {parentContract.Code}", $"Phụ lục {a.Code}", rows, related);
        return new ApprovalDocumentContent(a.Id, a.Code, a.Name, a.CreatedBy, fields, StoredAttachments.FromJson(a.Attachments), comparison);
    }

    private static List<string> ParseChangeTypes(string? json) =>
        json is null ? [] : JsonSerializer.Deserialize<List<string>>(json) ?? [];

    private static string DescribeChangeTypes(List<string> changeTypes) =>
        string.Join(", ", changeTypes.Select(t => ChangeTypeLabels.GetValueOrDefault(t, t)));

    /// <summary>Cùng quy tắc với xem chi tiết Phụ lục: người không được xem mọi Hợp đồng chỉ xem Phụ lục mình phụ trách.</summary>
    public bool CanView(ApprovalDocumentContent document, ICurrentUser user) =>
        user.HasPermission(Permissions.AmendmentView)
        && (user.HasPermission(Permissions.ContractViewAll) || document.OwnerId == user.Id);

    // Ngày lưu là 00:00 UTC của ngày người dùng chọn (ContractsController.ToUtcMidnight).
    private static string FormatDate(DateTimeOffset? date) =>
        date is { } d ? d.UtcDateTime.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "—";
}
