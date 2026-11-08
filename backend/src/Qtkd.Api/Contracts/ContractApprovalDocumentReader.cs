using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Contracts;

/// <summary>Cho module Phê duyệt đọc Hợp đồng mà không truy cập trực tiếp bảng của module này (ADR 0005).</summary>
public sealed class ContractApprovalDocumentReader(AppDbContext db) : IApprovalDocumentReader
{
    private static readonly NumberFormatInfo MoneyFormat = new() { NumberGroupSeparator = ".", NumberDecimalSeparator = "," };

    public string DocumentType => ApprovalSeed.ContractDocumentType;

    public string DocumentTypeName => "Hợp đồng";

    public async Task<IReadOnlyDictionary<Guid, ApprovalDocumentSummary>> GetSummariesAsync(
        IReadOnlyCollection<Guid> documentIds,
        CancellationToken cancellationToken) =>
        await db.Set<Contract>()
            .AsNoTracking()
            .Where(c => documentIds.Contains(c.Id))
            .Select(c => new ApprovalDocumentSummary(c.Id, c.Code, c.Name, c.Customer.Name, c.Customer.TaxCode))
            .ToDictionaryAsync(s => s.DocumentId, cancellationToken);

    public async Task<ApprovalDocumentContent?> GetContentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var row = await db.Set<Contract>()
            .AsNoTracking()
            .Where(c => c.Id == documentId)
            .Select(c => new
            {
                Contract = c,
                CustomerName = c.Customer.Name,
                CustomerCode = c.Customer.Code,
                CustomerTaxCode = c.Customer.TaxCode,
                OwnerName = c.Owner.FullName,
                OwnerDepartment = c.Owner.Department.Name,
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var contract = row.Contract;
        return new ApprovalDocumentContent(
            contract.Id,
            contract.Code,
            contract.Name,
            contract.OwnerId,
            [
                new("Khách hàng", $"{row.CustomerName} ({row.CustomerCode})"),
                new("Mã số thuế", row.CustomerTaxCode),
                new("Thời gian hiệu lực", $"{FormatDate(contract.StartDate)} - {FormatDate(contract.EndDate)}"),
                new("Giá trị", $"{contract.Value.ToString("#,##0.##", MoneyFormat)} {contract.Currency}"),
                new("Điều khoản thanh toán", contract.PaymentTerms),
                new("Điều khoản dịch vụ", contract.ServiceTerms),
                new("Người phụ trách", $"{row.OwnerName} - {row.OwnerDepartment}"),
            ]);
    }

    /// <summary>Cùng quy tắc với xem chi tiết Hợp đồng: Nhân viên Kinh doanh chỉ xem Hợp đồng mình phụ trách (docs/deferred.md).</summary>
    public bool CanView(ApprovalDocumentContent document, ICurrentUser user) =>
        user.RoleCode != IdentitySeed.Roles.NhanVienKinhDoanh.Code || document.OwnerId == user.Id;

    private static string FormatDate(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
