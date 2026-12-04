using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.Pricing;

[Collection(ApiCollection.Name)]
public partial class PriceListTests(RealContractApiFactory api)
{
    [Theory]
    [InlineData("100")]
    [InlineData("12.34")]
    [InlineData("9999999999999999.99")]
    public async Task Create_multiple_lines_read_detail_and_replay_same_request_without_duplicates(string price)
    {
        var (customerId, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var key = Guid.NewGuid();
        using var first = await Create(client, customerId, services, key, price: price);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var detail = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Draft", detail.GetProperty("status").GetString());
        Assert.Equal(1, detail.GetProperty("versionNumber").GetInt32());
        Assert.Equal(2, detail.GetProperty("lines").GetArrayLength());
        Assert.All(detail.GetProperty("lines").EnumerateArray(), line => Assert.Equal("Container", line.GetProperty("unit").GetString()));
        Assert.All(detail.GetProperty("lines").EnumerateArray(), line => Assert.Equal(decimal.Parse(price, CultureInfo.InvariantCulture), decimal.Parse(line.GetProperty("unitPrice").GetString()!, CultureInfo.InvariantCulture)));
        var id = detail.GetProperty("id").GetGuid();
        using var retry = await Create(client, customerId, services, key, price: price);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(id, (await retry.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        var saved = await client.GetFromJsonAsync<JsonElement>($"/api/v1/pricelists/{id}");
        Assert.StartsWith("BG-", saved.GetProperty("code").GetString());
        using var changed = await Create(client, customerId, services, key, price: "200");
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
    }

    private async Task<(Guid CustomerId, Guid[] Services)> Fixture()
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = "KH-" + Guid.NewGuid().ToString("N")[..9],
            Name = "Pricing customer",
            TaxCode = Random.Shared.NextInt64(1000000000, 9999999999).ToString(),
            Address = "Test",
            Representative = "Test",
            ContactPerson = "Test",
            Phone = "0901234567",
            Status = CustomerStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        var unit = await db.Set<UnitOfMeasure>().SingleOrDefaultAsync(u => u.Name == "Container");
        if (unit is null) { unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Container" }; db.Add(unit); }
        var tax = new TaxRate { Id = Guid.NewGuid(), Name = "VAT-" + Guid.NewGuid().ToString("N"), Rate = 0.1m };
        db.AddRange(customer, tax);
        db.Add(PriceListTestData.Contract(customer.Id));
        var services = Enumerable.Range(0, 2).Select(_ => new Service
        {
            Id = Guid.NewGuid(),
            Code = "S" + Guid.NewGuid().ToString("N")[..20],
            Name = "Logistics service",
            ServiceGroupId = CatalogSeed.Groups[0].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax.Id,
        }).ToArray();
        db.AddRange(services);
        await db.SaveChangesAsync();
        return (customer.Id, services.Select(s => s.Id).ToArray());
    }

    private async Task<HttpResponseMessage> Create(HttpClient client, Guid customer, Guid[] services, Guid? key = null,
        string price = "100", string start = "2027-01-01", string end = "2027-01-31", Guid? groupId = null, bool includeContract = true)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(customer.ToString()), "CustomerId" },
            { new StringContent(start), "StartDate" },
            { new StringContent(end), "EndDate" },
        };
        if (includeContract && await PriceListTestData.ContractId(api, customer) is { } contractId)
            form.Add(new StringContent(contractId.ToString()), "ContractId");
        if (groupId.HasValue) form.Add(new StringContent(groupId.Value.ToString()), "ServiceGroupId");
        for (var i = 0; i < services.Length; i++)
        {
            form.Add(new StringContent(services[i].ToString()), $"Lines[{i}].ServiceId");
            form.Add(new StringContent(price), $"Lines[{i}].UnitPrice");
            form.Add(new StringContent("Điều kiện áp dụng dòng giá"), $"Lines[{i}].Note");
        }
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/pricelists") { Content = form };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString());
        return await client.SendAsync(request);
    }
}
