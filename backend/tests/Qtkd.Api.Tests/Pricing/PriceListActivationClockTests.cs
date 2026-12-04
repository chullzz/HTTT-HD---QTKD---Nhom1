using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.Pricing;

public partial class PriceListVersionTests
{
    [Fact]
    public async Task Hosted_activation_job_uses_its_clock_and_activates_when_the_start_date_arrives()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var id = await CreatedId(await Create(sales, customer, services));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == id)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Approved"));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Pricing:ActivationJobEnabled"] = "true",
        }).Build();
        var scopes = api.Services.GetRequiredService<IServiceScopeFactory>();
        using (var before = new PriceListActivationJob(scopes, config, NullLogger<PriceListActivationJob>.Instance,
                   new ActivationClock(DateTimeOffset.Parse("2026-12-31T23:59:59Z"))))
        {
            await before.StartAsync(default);
            await Task.Delay(200);
            await before.StopAsync(default);
        }
        Assert.Equal("Approved", await Status(id));
        using var due = new PriceListActivationJob(scopes, config, NullLogger<PriceListActivationJob>.Instance,
            new ActivationClock(DateTimeOffset.Parse("2027-01-01T00:00:00Z")));
        await due.StartAsync(default);
        try
        {
            for (var attempt = 0; attempt < 100 && await Status(id) != "Active"; attempt++)
                await Task.Delay(50);
            Assert.Equal("Active", await Status(id));
        }
        finally { await due.StopAsync(default); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Http_activation_cannot_use_a_caller_supplied_future_clock(bool batch)
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var start = DateTimeOffset.UtcNow.AddMonths(3).ToString("yyyy-MM-dd");
        var end = DateTimeOffset.UtcNow.AddMonths(4).ToString("yyyy-MM-dd");
        var id = await CreatedId(await Create(sales, customer, services, start: start, end: end));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == id)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Approved"));
        var path = batch ? "activate-due" : $"{id}/activate";
        using var response = await sales.PostAsync($"/api/v1/pricelists/{path}?asOf={end}T00:00:00Z", null);
        Assert.Equal(batch ? HttpStatusCode.OK : HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Approved", await Status(id));
    }

    private sealed class ActivationClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
