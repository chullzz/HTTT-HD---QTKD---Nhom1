using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Pricing;

public partial class PriceListVersionTests
{
    [Theory]
    [InlineData("Active")]
    [InlineData("Expired")]
    public async Task Renewal_creates_one_draft_version_and_preserves_previous_prices(string status)
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var parentId = await CreatedId(await Create(sales, customer, services));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == parentId)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, status));
        var key = Guid.NewGuid();
        var responses = await Task.WhenAll(
            CreateVersion(sales, parentId, services, key: key, price: "100.00", isRenewal: true),
            CreateVersion(sales, parentId, services, key: key, price: "100.00", isRenewal: true));
        Assert.Contains(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.All(responses, response => Assert.True(response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK));
        var saved = (await responses[0].Content.ReadFromJsonAsync<PriceListDetail>())!;
        Assert.Equal(("Draft", 2, parentId, "2027-02-01", "2027-02-28"),
            (saved.Status, saved.VersionNumber, saved.PreviousVersionId!.Value, saved.StartDate, saved.EndDate));
        Assert.All(saved.Lines, line => Assert.Equal("100.00", line.UnitPrice));
        Assert.Equal(status, await Status(parentId));
        using var scope2 = api.Services.CreateScope();
        var db = scope2.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.Set<PriceList>().CountAsync(p => p.PreviousVersionId == parentId));
        Assert.True(await db.Set<SystemAuditLog>().AnyAsync(log => log.EntityId == saved.Id && log.Action == "RenewPriceList"));
        foreach (var response in responses) response.Dispose();
    }

    [Theory]
    [InlineData("2027-02-02", "2027-02-28", "100.00")]
    [InlineData("2027-02-01", "2041-01-01", "100.00")]
    [InlineData("2027-02-01", "2027-02-28", "150.00")]
    public async Task Renewal_rejects_gaps_contract_overruns_and_price_changes(string start, string end, string price)
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var parentId = await CreatedId(await Create(sales, customer, services));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == parentId)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));
        using var response = await CreateVersion(sales, parentId, services, start: start, end: end, price: price, isRenewal: true);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(14, true)]
    [InlineData(15, false)]
    public async Task Expiry_alerts_include_overdue_and_the_full_fourteen_day_window(int days, bool expected)
    {
        var (customer, services) = await Fixture();
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var id = await CreatedId(await Create(sales, customer, services, start: today.AddDays(-30).ToString("yyyy-MM-dd"), end: today.AddDays(days).ToString("yyyy-MM-dd")));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == id)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));
        var alerts = (await sales.GetFromJsonAsync<List<PriceListExpiryAlert>>("/api/v1/pricelists/expiry-alerts"))!;
        Assert.Equal(expected, alerts.Any(alert => alert.Id == id));
        using var otherSales = api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        Assert.DoesNotContain((await otherSales.GetFromJsonAsync<List<PriceListExpiryAlert>>("/api/v1/pricelists/expiry-alerts"))!, alert => alert.Id == id);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await director.GetAsync("/api/v1/pricelists/expiry-alerts")).StatusCode);
    }

    [Fact]
    public async Task Alert_remains_for_a_draft_successor_and_clears_after_all_services_have_approved_coverage()
    {
        var (customer, services) = await Fixture();
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var id = await CreatedId(await Create(sales, customer, services, start: today.AddDays(-30).ToString("yyyy-MM-dd"), end: today.ToString("yyyy-MM-dd")));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == id)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));
        var successor = await CreatedId(await CreateVersion(sales, id, services, price: "100.00", isRenewal: true,
            start: today.AddDays(1).ToString("yyyy-MM-dd"), end: today.AddDays(30).ToString("yyyy-MM-dd")));
        var alerts = (await sales.GetFromJsonAsync<List<PriceListExpiryAlert>>("/api/v1/pricelists/expiry-alerts"))!;
        Assert.Equal(successor, alerts.Single(alert => alert.Id == id).PendingVersionId);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, await Submit(sales, successor), "Approve", null)).StatusCode);
        Assert.DoesNotContain((await sales.GetFromJsonAsync<List<PriceListExpiryAlert>>("/api/v1/pricelists/expiry-alerts"))!, alert => alert.Id == id);
    }

    [Fact]
    public async Task Approval_revalidates_contract_dates_and_rolls_back_the_decision_when_they_changed()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var id = await CreatedId(await Create(sales, customer, services));
        var round = await Submit(sales, id);
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Contract>().Where(c => c.CustomerId == customer)
                .ExecuteUpdateAsync(c => c.SetProperty(x => x.ExpiryDate, DateTimeOffset.Parse("2027-01-15T00:00:00Z")));
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await Decide(director, round, "Approve", null)).StatusCode);
        Assert.Equal("PendingApproval", await Status(id));
        await AssertRunning(round);
    }

    [Fact]
    public async Task Editing_and_creating_versions_cannot_extend_beyond_the_contract()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var id = await CreatedId(await Create(sales, customer, services));
        var detail = await Detail(sales, id);
        using var edit = await Update(sales, id, detail.Version, customer, services, "100", "2027-01-01", "2041-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, edit.StatusCode);
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == id)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));
        using var version = await CreateVersion(sales, id, services, end: "2041-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, version.StatusCode);
        using var revoked = ClientWithout(IdentitySeed.Users.MinhAnh.Id, Permissions.PriceListCreate);
        using var unauthorized = await CreateVersion(revoked, id, services, price: "100.00", isRenewal: true);
        Assert.Equal(HttpStatusCode.Forbidden, unauthorized.StatusCode);
    }

    [Fact]
    public async Task Multiple_versions_follow_one_contract_and_an_approved_successor_blocks_a_second_branch()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var first = await CreatedId(await Create(sales, customer, services));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == first)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));
        var second = await CreatedId(await CreateVersion(sales, first, services, price: "100.00", isRenewal: true));
        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, await Submit(sales, second), "Approve", null)).StatusCode);
        using var duplicate = await CreateVersion(sales, first, services, start: "2027-03-01", end: "2027-03-31");
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<PriceListOperations>().ActivateVersionAsync(second, DateTimeOffset.Parse("2027-02-01T00:00:00Z"), default);
        var third = await CreatedId(await CreateVersion(sales, second, services, price: "100.00", isRenewal: true,
            start: "2027-03-01", end: "2027-03-31"));
        Assert.Equal(3, (await Detail(sales, third)).VersionNumber);
        Assert.Equal((await Detail(sales, first)).ContractId, (await Detail(sales, third)).ContractId);
    }

    [Fact]
    public async Task Contract_ending_with_the_price_list_needs_no_expiry_alert()
    {
        var (customer, services) = await Fixture();
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var id = await CreatedId(await Create(sales, customer, services, start: today.AddDays(-30).ToString("yyyy-MM-dd"), end: today.ToString("yyyy-MM-dd")));
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<PriceList>().Where(p => p.Id == id).ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));
            await db.Set<Contract>().Where(c => c.CustomerId == customer).ExecuteUpdateAsync(c => c.SetProperty(x => x.ExpiryDate, PriceListOperations.UtcDate(today)));
        }
        Assert.DoesNotContain((await sales.GetFromJsonAsync<List<PriceListExpiryAlert>>("/api/v1/pricelists/expiry-alerts"))!, alert => alert.Id == id);
    }
}
