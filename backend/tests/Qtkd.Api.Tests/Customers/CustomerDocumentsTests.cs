using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.Customers;

/// <summary>Tra cứu hồ sơ theo Khách hàng (đề bài mục 4.1): đúng Khách hàng, đúng quyền từng nhóm hồ sơ.</summary>
[Collection(ApiCollection.Name)]
public class CustomerDocumentsTests(ApiFactory api)
{
    private const string Endpoint = "/api/v1/customer-documents";

    [Fact]
    public async Task Sales_sees_every_document_of_the_customer_but_only_opens_own_ones()
    {
        var seeded = await Seed();
        await Seed(); // hồ sơ của Khách hàng khác không được lẫn vào
        using var owner = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var colleague = api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);

        var own = await Read(owner, seeded.CustomerId);

        Assert.Equal(seeded.CustomerId, own.Customer.Id);
        Assert.Equal([seeded.ContractId, seeded.AddendumId], own.Contracts!.Select(c => c.Id));
        var contract = own.Contracts![0];
        Assert.True(contract.CanOpen);
        Assert.Equal(1000m, contract.ContractValue);
        Assert.Equal(contract.Code, own.Contracts[1].ParentContractCode);
        var priceList = Assert.Single(own.PriceLists!);
        Assert.Equal((seeded.PriceListId, true, contract.Code), (priceList.Id, priceList.CanOpen, priceList.ContractCode));
        var sheet = Assert.Single(own.PaymentSheets!);
        Assert.Equal((seeded.PaymentSheetId, "Tháng 11/2026"), (sheet.Id, sheet.PeriodName));
        // Kinh doanh không có Settlement.View: thấy bảng tồn tại nhưng không thấy số tiền, không mở được.
        Assert.False(sheet.CanOpen);
        Assert.Null(sheet.GrandTotal);

        var others = await Read(colleague, seeded.CustomerId);
        Assert.Equal(2, others.Contracts!.Count);
        Assert.All(others.Contracts, c => Assert.True(!c.CanOpen && c.ContractValue is null));
        Assert.False(Assert.Single(others.PriceLists!).CanOpen);
    }

    [Fact]
    public async Task Other_roles_only_receive_document_groups_they_may_view()
    {
        var seeded = await Seed();
        using var accountant = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);
        using var legal = api.CreateClientAs(IdentitySeed.Users.QuocMinh.Id);

        var billing = await Read(accountant, seeded.CustomerId);
        var sheet = Assert.Single(billing.PaymentSheets!);
        Assert.True(sheet.CanOpen);
        Assert.Equal(1080m, sheet.GrandTotal);
        Assert.All(billing.Contracts!, c => Assert.True(c.CanOpen));

        var legalView = await Read(legal, seeded.CustomerId);
        Assert.All(legalView.Contracts!, c => Assert.True(c.CanOpen));
        Assert.Null(legalView.PriceLists);
        Assert.Null(legalView.PaymentSheets);

        var customers = await legal.GetFromJsonAsync<List<CustomerSummary>>(Endpoint);
        Assert.Contains(customers!, c => c.Id == seeded.CustomerId);
    }

    [Fact]
    public async Task Unknown_customer_returns_404_and_anonymous_returns_401()
    {
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await sales.GetAsync($"{Endpoint}/{Guid.NewGuid()}")).StatusCode);

        using var anonymous = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Endpoint)).StatusCode);
    }

    private static async Task<CustomerDocuments> Read(HttpClient client, Guid customerId) =>
        (await client.GetFromJsonAsync<CustomerDocuments>($"{Endpoint}/{customerId}"))!;

    private async Task<(Guid CustomerId, Guid ContractId, Guid AddendumId, Guid PriceListId, Guid PaymentSheetId)> Seed()
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var key = Guid.NewGuid().ToString("N")[..8];
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-{key}",
            Name = $"Khách hàng tra cứu {key}",
            TaxCode = key,
            Address = "Cảng",
            Representative = "Đại diện",
            ContactPerson = "Liên hệ",
            Phone = "0901234567",
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"HD-{key}",
            CustomerId = customer.Id,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Name = "Hợp đồng tra cứu",
            ContractValue = 1000m,
            Status = ContractStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        var addendum = new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"HD-{key}-PL01",
            CustomerId = customer.Id,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Name = "Phụ lục tra cứu",
            IsAddendum = true,
            ParentContractId = contract.Id,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        var priceList = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = $"BG-{key}",
            CustomerId = customer.Id,
            ContractId = contract.Id,
            DocumentTypeId = DocumentTypeSeed.PriceList.Id,
            EffectiveFrom = DateTimeOffset.UtcNow,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        var period = new ProductionPeriod
        {
            Id = Guid.NewGuid(),
            ContractId = contract.Id,
            PeriodName = "Tháng 11/2026",
            PeriodStart = DateTimeOffset.UtcNow.AddDays(-30),
            PeriodEnd = DateTimeOffset.UtcNow,
        };
        var sheet = new PaymentSheet
        {
            Id = Guid.NewGuid(),
            Code = $"TT-{key}",
            CustomerId = customer.Id,
            ContractId = contract.Id,
            PeriodId = period.Id,
            DocumentTypeId = DocumentTypeSeed.PaymentSheet.Id,
            GrandTotal = 1080m,
            CreatedBy = IdentitySeed.Users.ThuHuong.Id,
        };
        db.AddRange(customer, contract, addendum, priceList, period, sheet);
        await db.SaveChangesAsync();
        return (customer.Id, contract.Id, addendum.Id, priceList.Id, sheet.Id);
    }
}
