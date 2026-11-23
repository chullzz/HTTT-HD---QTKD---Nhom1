using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Customers;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Pricing;

public sealed class PriceListApprovalDocumentReader(AppDbContext db, PriceListOperations operations) : IApprovalDocumentReader
{
    public string DocumentType => ApprovalSeed.PriceListDocumentType;
    public string DocumentTypeName => "Bảng giá";
    public bool SupportsDecisions => false; // TASK-34 enables decisions after its business rules are implemented.

    public async Task<IReadOnlyDictionary<Guid, ApprovalDocumentSummary>> GetSummariesAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken) =>
        await (from p in db.Set<PriceList>().AsNoTracking()
               join c in db.Set<Customer>() on p.CustomerId equals c.Id into customers
               from c in customers.DefaultIfEmpty()
               where documentIds.Contains(p.Id)
               select new ApprovalDocumentSummary(p.Id, p.Code, "Bảng giá " + p.Code, c == null ? null : c.Name, c == null ? null : c.TaxCode))
            .ToDictionaryAsync(s => s.DocumentId, cancellationToken);

    public async Task<ApprovalDocumentContent?> GetContentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var p = await operations.DetailAsync(documentId, cancellationToken);
        if (p is null) return null;
        var fields = new List<ApprovalDocumentField>
        {
            new("Khách hàng", p.CustomerName ?? "—"), new("Hợp đồng", p.ContractCode ?? "Áp dụng theo Khách hàng"),
            new("Nhóm dịch vụ", p.ServiceGroupName ?? "Tất cả nhóm"),
            new("Thời gian hiệu lực", $"{p.StartDate} - {p.EndDate ?? "Không xác định"}"),
            new("Phiên bản bảng giá", p.VersionNumber.ToString(CultureInfo.InvariantCulture)),
        };
        fields.AddRange(p.Lines.Select(l => new ApprovalDocumentField($"{l.ServiceCode} - {l.ServiceName}",
            $"{decimal.Parse(l.UnitPrice, CultureInfo.InvariantCulture).ToString("N2", CultureInfo.GetCultureInfo("vi-VN"))} / {l.Unit}" + (string.IsNullOrWhiteSpace(l.Note) ? "" : $" · {l.Note}"))));
        fields.Add(new("Ghi chú", p.Note ?? "—"));
        var json = await db.Set<PriceList>().Where(x => x.Id == documentId).Select(x => x.Attachments).SingleAsync(cancellationToken);
        return new(p.Id, p.Code, "Bảng giá " + p.Code, p.OwnerId, fields, StoredAttachments.FromJson(json));
    }

    public bool CanView(ApprovalDocumentContent document, ICurrentUser user) => PriceListAccess.CanRead(document.OwnerId, user);
}
