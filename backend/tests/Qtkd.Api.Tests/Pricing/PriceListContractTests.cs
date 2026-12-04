using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.Pricing;

public partial class PriceListTests
{
    [Fact]
    public async Task Creating_a_price_list_requires_a_contract()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var response = await Create(sales, customer, services, includeContract: false);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("contractId", out _));
    }

    [Theory]
    [InlineData("2026-12-31", "2027-06-30", "startDate")]
    [InlineData("2027-01-01", "2028-01-01", "endDate")]
    [InlineData("2027-01-01", "2027-12-31", null)]
    public async Task Price_list_dates_must_fit_the_contract_including_boundaries(string start, string end, string? error)
    {
        var (customer, services) = await Fixture();
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Contract>().Where(c => c.CustomerId == customer)
                .ExecuteUpdateAsync(c => c.SetProperty(x => x.EffectiveDate, DateTimeOffset.Parse("2027-01-01T00:00:00Z"))
                    .SetProperty(x => x.ExpiryDate, DateTimeOffset.Parse("2027-12-31T00:00:00Z")));
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var response = await Create(sales, customer, services, start: start, end: end);
        Assert.Equal(error is null ? HttpStatusCode.Created : HttpStatusCode.BadRequest, response.StatusCode);
        if (error is not null)
            Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty(error, out _));
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Cancelled")]
    [InlineData("Expired")]
    public async Task Invalid_contract_status_is_rejected(string status)
    {
        var (customer, services) = await Fixture();
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Contract>().Where(c => c.CustomerId == customer)
                .ExecuteUpdateAsync(c => c.SetProperty(x => x.Status, Enum.Parse<ContractStatus>(status)));
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var response = await Create(sales, customer, services);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Legacy_contractless_price_list_remains_readable_but_cannot_be_submitted()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var response = await Create(sales, customer, services);
        var price = (await response.Content.ReadFromJsonAsync<PriceListDetail>())!;
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == price.Id)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.ContractId, (Guid?)null));
        Assert.Equal(HttpStatusCode.OK, (await sales.GetAsync($"/api/v1/pricelists/{price.Id}")).StatusCode);
        using var submitted = await sales.PostAsync($"/api/v1/pricelists/{price.Id}/submit", null);
        Assert.Equal(HttpStatusCode.BadRequest, submitted.StatusCode);
    }
}
