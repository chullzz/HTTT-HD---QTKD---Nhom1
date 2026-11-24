using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Customers;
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
        await (
            from contract in db.Set<Contract>().AsNoTracking()
            join customer in db.Set<Customer>() on contract.CustomerId equals customer.Id
            where documentIds.Contains(contract.Id)
            select new ApprovalDocumentSummary(contract.Id, contract.Code, contract.Name, customer.Name, customer.TaxCode))
            .ToDictionaryAsync(s => s.DocumentId, cancellationToken);

    public async Task<ApprovalDocumentContent?> GetContentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var row = await (
            from contract in db.Set<Contract>().AsNoTracking()
            join customer in db.Set<Customer>() on contract.CustomerId equals customer.Id
            join owner in db.Set<User>() on contract.CreatedBy equals owner.Id
            where contract.Id == documentId
            select new
            {
                Contract = contract,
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

        var c = row.Contract;
        return new ApprovalDocumentContent(
            c.Id,
            c.Code,
            c.Name,
            c.CreatedBy,
            [
                new("Khách hàng", $"{row.CustomerName} ({row.CustomerCode})"),
                new("Mã số thuế", row.CustomerTaxCode),
                new("Thời gian hiệu lực", $"{FormatDate(c.EffectiveDate)} - {FormatDate(c.ExpiryDate)}"),
                new("Giá trị", c.ContractValue is { } value ? $"{value.ToString("#,##0.##", MoneyFormat)} {c.Currency}" : "—"),
                new("Điều khoản thanh toán", c.PaymentTerms ?? "—"),
                new("Điều khoản dịch vụ", c.ServiceTerms ?? "—"),
                new("Người phụ trách", $"{row.OwnerName} - {row.OwnerDepartment}"),
            ],
            StoredAttachments.FromJson(c.Attachments));
    }

    /// <summary>Cùng quy tắc với xem chi tiết Hợp đồng: Nhân viên Kinh doanh chỉ xem Hợp đồng mình phụ trách (docs/deferred.md).</summary>
    public bool CanView(ApprovalDocumentContent document, ICurrentUser user) =>
        user.HasPermission(Permissions.ContractView)
        && (user.HasPermission(Permissions.ContractViewAll) || document.OwnerId == user.Id);

    // Ngày hiệu lực lưu là 00:00 UTC của ngày người dùng chọn (ContractsController.ToUtcMidnight).
    private static string FormatDate(DateTimeOffset? date) =>
        date is { } d ? d.UtcDateTime.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "—";
}
