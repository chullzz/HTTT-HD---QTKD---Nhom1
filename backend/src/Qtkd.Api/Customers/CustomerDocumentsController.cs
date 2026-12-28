using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Customers;

public record CustomerContractDocument(
    Guid Id,
    string Code,
    string Name,
    bool IsAddendum,
    Guid? ParentContractId,
    string? ParentContractCode,
    string Status,
    DateTimeOffset? EffectiveDate,
    DateTimeOffset? ExpiryDate,
    decimal? ContractValue,
    string Currency,
    string OwnerName,
    bool CanOpen);

public record CustomerPriceListDocument(
    Guid Id,
    string Code,
    int VersionNumber,
    Guid? ContractId,
    string? ContractCode,
    string Status,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo,
    string OwnerName,
    bool CanOpen);

public record CustomerPaymentSheetDocument(
    Guid Id,
    string Code,
    bool IsAdjustment,
    Guid ContractId,
    string? ContractCode,
    string? PeriodName,
    string Status,
    decimal? GrandTotal,
    DateTimeOffset CreatedAt,
    string OwnerName,
    bool CanOpen);

/// <summary>Nhóm hồ sơ là <c>null</c> khi người xem không có quyền với nhóm đó, khác với danh sách rỗng.</summary>
public record CustomerDocuments(
    CustomerSummary Customer,
    IReadOnlyList<CustomerContractDocument>? Contracts,
    IReadOnlyList<CustomerPriceListDocument>? PriceLists,
    IReadOnlyList<CustomerPaymentSheetDocument>? PaymentSheets);

/// <summary>
/// Tra cứu Hợp đồng, Phụ lục, Bảng giá và Bảng thanh toán theo Khách hàng cho nhân viên nội bộ (đề bài mục 4.1).
/// Chỉ trả thông tin nhận diện; số tiền và quyền mở chi tiết (<c>CanOpen</c>) theo đúng quy tắc của trang chi tiết từng loại hồ sơ.
/// </summary>
[ApiController]
[Route("api/v1/customer-documents")]
public sealed class CustomerDocumentsController(AppDbContext db, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>Danh sách Khách hàng để chọn; mở cho cả Pháp chế, Kế toán, Giám đốc vốn không có quyền <c>Customer.View</c>.</summary>
    [HttpGet]
    public async Task<ActionResult<List<CustomerSummary>>> ListCustomers(CancellationToken ct)
    {
        if (!CanSearch) return Forbid();

        var rows = await db.Set<Customer>().AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct);
        return rows.Select(ToSummary).ToList();
    }

    [HttpGet("{customerId:guid}")]
    public async Task<ActionResult<CustomerDocuments>> GetByCustomer(Guid customerId, CancellationToken ct)
    {
        if (!CanSearch) return Forbid();

        var customer = await db.Set<Customer>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == customerId, ct);
        if (customer is null)
            return NotFound(new { status = 404, title = "Không tìm thấy khách hàng", code = "customer.not_found" });

        return new CustomerDocuments(
            ToSummary(customer),
            SeesAllDocuments || currentUser.HasPermission(Permissions.ContractView) ? await ReadContracts(customerId, ct) : null,
            SeesAllDocuments || currentUser.HasPermission(Permissions.PriceListView) ? await ReadPriceLists(customerId, ct) : null,
            SeesAllDocuments || currentUser.HasPermission(Permissions.SettlementView) ? await ReadPaymentSheets(customerId, ct) : null);
    }

    private bool SeesAllDocuments => currentUser.HasPermission(Permissions.CustomerView);

    private bool CanSearch => SeesAllDocuments
        || currentUser.HasPermission(Permissions.ContractView)
        || currentUser.HasPermission(Permissions.SettlementView);

    private async Task<List<CustomerContractDocument>> ReadContracts(Guid customerId, CancellationToken ct)
    {
        var rows = await (
            from contract in db.Set<Contract>().AsNoTracking()
            join owner in db.Set<User>() on contract.CreatedBy equals owner.Id
            join parent in db.Set<Contract>() on contract.ParentContractId equals parent.Id into parents
            from parent in parents.DefaultIfEmpty()
            where contract.CustomerId == customerId
            orderby contract.Code
            select new { Contract = contract, ParentCode = parent != null ? parent.Code : null, OwnerName = owner.FullName })
            .ToListAsync(ct);

        return rows.Select(row =>
        {
            var contract = row.Contract;
            var canOpen = currentUser.HasPermission(Permissions.ContractView)
                && (currentUser.HasPermission(Permissions.ContractViewAll) || contract.CreatedBy == currentUser.Id);
            return new CustomerContractDocument(contract.Id, contract.Code, contract.Name, contract.IsAddendum,
                contract.ParentContractId, row.ParentCode, contract.Status.ToString(), contract.EffectiveDate,
                contract.ExpiryDate, canOpen ? contract.ContractValue : null, contract.Currency, row.OwnerName, canOpen);
        }).ToList();
    }

    private async Task<List<CustomerPriceListDocument>> ReadPriceLists(Guid customerId, CancellationToken ct)
    {
        var rows = await (
            from priceList in db.Set<PriceList>().AsNoTracking()
            join owner in db.Set<User>() on priceList.CreatedBy equals owner.Id
            join contract in db.Set<Contract>() on priceList.ContractId equals contract.Id into contracts
            from contract in contracts.DefaultIfEmpty()
            where priceList.CustomerId == customerId
            orderby priceList.Code, priceList.VersionNumber descending
            select new { PriceList = priceList, ContractCode = contract != null ? contract.Code : null, OwnerName = owner.FullName })
            .ToListAsync(ct);

        return rows.Select(row => new CustomerPriceListDocument(row.PriceList.Id, row.PriceList.Code,
            row.PriceList.VersionNumber, row.PriceList.ContractId, row.ContractCode, row.PriceList.Status,
            row.PriceList.EffectiveFrom, row.PriceList.EffectiveTo, row.OwnerName,
            currentUser.HasPermission(Permissions.PriceListView) && PriceListAccess.CanRead(row.PriceList.CreatedBy, currentUser)))
            .ToList();
    }

    private async Task<List<CustomerPaymentSheetDocument>> ReadPaymentSheets(Guid customerId, CancellationToken ct)
    {
        var canOpen = currentUser.HasPermission(Permissions.SettlementView);
        return await (
            from sheet in db.Set<PaymentSheet>().AsNoTracking()
            join owner in db.Set<User>() on sheet.CreatedBy equals owner.Id
            join contract in db.Set<Contract>() on sheet.ContractId equals contract.Id
            join period in db.Set<ProductionPeriod>() on sheet.PeriodId equals period.Id
            where sheet.CustomerId == customerId
            orderby sheet.CreatedAt descending
            select new CustomerPaymentSheetDocument(sheet.Id, sheet.Code, sheet.IsAdjustment, sheet.ContractId,
                contract.Code, period.PeriodName, sheet.Status, canOpen ? sheet.GrandTotal : null, sheet.CreatedAt,
                owner.FullName, canOpen))
            .ToListAsync(ct);
    }

    // Chuyển enum sang chuỗi sau khi đã lấy dữ liệu (ToString không dịch được sang SQL).
    private static CustomerSummary ToSummary(Customer c) => new(c.Id, c.Code, c.Name, c.TaxCode, c.Status.ToString());
}
