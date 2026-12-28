using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.CustomerPortal;

/// <summary>
/// Kiểm thử tích hợp Cổng khách hàng xem bảng giá đang áp dụng và lịch sử phiên bản (TASK-36, PB-58, UC-57).
/// </summary>
[Collection(ApiCollection.Name)]
public class CustomerPortalPriceListsTests(ApiFactory api)
{
    private const string Password = "KhachHang@123";
    private static long _taxCodeSequence = (DateTimeOffset.UtcNow.Ticks + 500_000) % 1_000_000_000;

    private sealed record RegisterResponse(Guid Id, string Status, bool EmailSent, string? ActivationUrl);
    private sealed record ErrorResponse(int Status, string Title, string Detail, string Code, Dictionary<string, string[]>? Errors);

    private sealed record PortalPriceListLineDto(
        Guid ServiceId,
        string ServiceCode,
        string ServiceName,
        string Unit,
        string UnitPrice,
        string? Note,
        string? PreviousUnitPrice,
        Guid? ServiceGroupId = null,
        string? ServiceGroupName = null);

    private sealed record PortalPriceListItemDto(
        Guid Id,
        string Code,
        int VersionNumber,
        Guid? PreviousVersionId,
        string Status,
        bool IsCurrent,
        Guid? ContractId,
        string? ContractCode,
        string? ContractName,
        Guid? ServiceGroupId,
        string? ServiceGroupName,
        DateTimeOffset EffectiveFrom,
        DateTimeOffset? EffectiveTo,
        string? Note,
        bool HasHistory,
        List<PortalPriceListLineDto> Lines);

    private sealed record PortalPriceListDetailDto(
        Guid Id,
        string Code,
        int VersionNumber,
        Guid? PreviousVersionId,
        string? PreviousVersionCode,
        int? PreviousVersionNumber,
        string Status,
        bool IsCurrent,
        Guid? ContractId,
        string? ContractCode,
        string? ContractName,
        Guid? ServiceGroupId,
        string? ServiceGroupName,
        DateTimeOffset EffectiveFrom,
        DateTimeOffset? EffectiveTo,
        string? Note,
        bool HasHistory,
        List<PortalPriceListLineDto> Lines);

    private sealed record PortalPriceListVersionEntryDto(
        Guid Id,
        string Code,
        int VersionNumber,
        Guid? PreviousVersionId,
        string Status,
        bool IsCurrent,
        string? ContractCode,
        DateTimeOffset EffectiveFrom,
        DateTimeOffset? EffectiveTo,
        int LineCount);

    private sealed record PortalPriceListVersionsDto(
        Guid PriceListId,
        bool HasHistory,
        List<PortalPriceListVersionEntryDto> Versions);

    [Fact]
    public async Task Anonymous_internal_and_logged_out_tokens_receive_401_on_all_price_list_endpoints()
    {
        var sampleId = Guid.NewGuid();
        var endpoints = new[]
        {
            "/api/v1/customer-portal/price-lists",
            $"/api/v1/customer-portal/price-lists/{sampleId}",
            $"/api/v1/customer-portal/price-lists/{sampleId}/versions"
        };

        var anonymousClient = api.CreateClient();
        var adminClient = api.CreateClientAs(IdentitySeed.Users.Admin.Id);
        var salesClient = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        var (email, _) = await CreateActiveAccountAsync();
        var login = await LoginPortalAsync(email);
        var revokedClient = PortalClient(login.AccessToken);
        var logout = await api.CreateClient().PostAsJsonAsync(
            "/api/v1/customer-portal/auth/logout",
            new CustomerRefreshRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);

        foreach (var endpoint in endpoints)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymousClient.GetAsync(endpoint)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await adminClient.GetAsync(endpoint)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await salesClient.GetAsync(endpoint)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await revokedClient.GetAsync(endpoint)).StatusCode);
        }
    }

    [Fact]
    public async Task Unlinked_customer_account_receives_403_not_linked_on_all_price_list_endpoints()
    {
        var (email, _) = await CreateActiveAccountAsync();
        var login = await LoginPortalAsync(email);
        var portal = PortalClient(login.AccessToken);
        var sampleId = Guid.NewGuid();

        foreach (var endpoint in new[]
        {
            "/api/v1/customer-portal/price-lists?includeHistory=true",
            $"/api/v1/customer-portal/price-lists/{sampleId}",
            $"/api/v1/customer-portal/price-lists/{sampleId}/versions"
        })
        {
            var response = await portal.GetAsync(endpoint);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
            Assert.Equal("customer_portal.not_linked", error?.Code);
        }
    }

    [Fact]
    public async Task Default_list_returns_only_own_active_price_lists_with_lines_and_scope()
    {
        var ownTaxCode = NextTaxCode();
        var ownCustomer = SeedCustomer(ownTaxCode);
        var otherCustomer = SeedCustomer(NextTaxCode());
        var contract = SeedContract(ownCustomer.Id, ContractStatus.Active);
        var serviceA = SeedService("DV-A", "Bốc xếp hàng container", CatalogSeed.Groups[2].Id, "Container");
        var serviceB = SeedService("DV-B", "Vận chuyển đường bộ", CatalogSeed.Groups[0].Id, "Chuyến");

        var v1Superseded = SeedPriceList(
            ownCustomer.Id,
            "Superseded",
            versionNumber: 1,
            contractId: contract.Id,
            serviceGroupId: CatalogSeed.Groups[0].Id,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-60),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(-10),
            lines: [(serviceB.Id, "Chuyến", 2_000_000m, "Giá cũ")]);

        var v2Active = SeedPriceList(
            ownCustomer.Id,
            "Active",
            versionNumber: 2,
            previousVersionId: v1Superseded.Id,
            contractId: contract.Id,
            serviceGroupId: CatalogSeed.Groups[0].Id,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-5),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(30),
            note: "Áp dụng quý hiện tại",
            lines:
            [
                (serviceB.Id, "Chuyến", 2_500_000.50m, "Đã điều chỉnh"),
                (serviceA.Id, "Container", 900_000m, null)
            ]);

        SeedPriceList(ownCustomer.Id, "Draft", lines: [(serviceA.Id, "Container", 100_000m, null)]);
        SeedPriceList(ownCustomer.Id, "PendingApproval", lines: [(serviceA.Id, "Container", 100_000m, null)]);
        SeedPriceList(ownCustomer.Id, "RevisionRequested", lines: [(serviceA.Id, "Container", 100_000m, null)]);
        SeedPriceList(ownCustomer.Id, "Rejected", lines: [(serviceA.Id, "Container", 100_000m, null)]);
        SeedPriceList(ownCustomer.Id, "Approved", effectiveFrom: DateTimeOffset.UtcNow.AddDays(10), effectiveTo: DateTimeOffset.UtcNow.AddDays(60), lines: [(serviceA.Id, "Container", 100_000m, null)]);
        SeedPriceList(ownCustomer.Id, "Expired", effectiveFrom: DateTimeOffset.UtcNow.AddDays(-90), effectiveTo: DateTimeOffset.UtcNow.AddDays(-30), lines: [(serviceA.Id, "Container", 100_000m, null)]);
        SeedPriceList(otherCustomer.Id, "Active", lines: [(serviceA.Id, "Container", 1_500_000m, null)]);

        var (email, _) = await CreateActiveAccountAsync(ownTaxCode);
        var login = await LoginPortalAsync(email);
        var portal = PortalClient(login.AccessToken);

        var response = await portal.GetAsync("/api/v1/customer-portal/price-lists");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var list = await response.Content.ReadFromJsonAsync<List<PortalPriceListItemDto>>();
        Assert.NotNull(list);
        var item = Assert.Single(list);
        Assert.Equal(v2Active.Id, item.Id);
        Assert.Equal(v2Active.Code, item.Code);
        Assert.Equal(2, item.VersionNumber);
        Assert.Equal("Active", item.Status);
        Assert.True(item.IsCurrent);
        Assert.True(item.HasHistory);
        Assert.Equal(contract.Id, item.ContractId);
        Assert.Equal(contract.Code, item.ContractCode);
        Assert.Equal(contract.Name, item.ContractName);
        Assert.Equal(CatalogSeed.Groups[0].Id, item.ServiceGroupId);
        Assert.Equal(CatalogSeed.Groups[0].Name, item.ServiceGroupName);
        Assert.Equal(v2Active.EffectiveFrom, item.EffectiveFrom, TimeSpan.FromMilliseconds(1));
        Assert.Equal(v2Active.EffectiveTo!.Value, item.EffectiveTo!.Value, TimeSpan.FromMilliseconds(1));
        Assert.Equal("Áp dụng quý hiện tại", item.Note);

        Assert.Equal(2, item.Lines.Count);
        Assert.Equal(serviceA.Code, item.Lines[0].ServiceCode);
        Assert.Equal("Bốc xếp hàng container", item.Lines[0].ServiceName);
        Assert.Equal("Container", item.Lines[0].Unit);
        Assert.Equal("900000.00", item.Lines[0].UnitPrice);

        Assert.Equal(serviceB.Code, item.Lines[1].ServiceCode);
        Assert.Equal("Vận chuyển đường bộ", item.Lines[1].ServiceName);
        Assert.Equal("Chuyến", item.Lines[1].Unit);
        Assert.Equal("2500000.50", item.Lines[1].UnitPrice);
        Assert.Equal("Đã điều chỉnh", item.Lines[1].Note);
    }

    [Fact]
    public async Task Include_history_returns_active_approved_superseded_and_expired_ordered_and_ignores_spoofed_customer_id()
    {
        var ownTaxCode = NextTaxCode();
        var ownCustomer = SeedCustomer(ownTaxCode);
        var otherCustomer = SeedCustomer(NextTaxCode());
        var service = SeedService("DV-HIST", "Lưu kho bãi", CatalogSeed.Groups[1].Id, "Ngày");

        var expired = SeedPriceList(
            ownCustomer.Id,
            "Expired",
            versionNumber: 1,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-120),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(-61),
            lines: [(service.Id, "Ngày", 500_000m, null)]);
        var superseded = SeedPriceList(
            ownCustomer.Id,
            "Superseded",
            versionNumber: 1,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-60),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(-1),
            lines: [(service.Id, "Ngày", 600_000m, null)]);
        var active = SeedPriceList(
            ownCustomer.Id,
            "Active",
            versionNumber: 2,
            previousVersionId: superseded.Id,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-2),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(45),
            lines: [(service.Id, "Ngày", 650_000m, null)]);

        SeedPriceList(ownCustomer.Id, "Draft", lines: [(service.Id, "Ngày", 700_000m, null)]);
        SeedPriceList(ownCustomer.Id, "PendingApproval", lines: [(service.Id, "Ngày", 700_000m, null)]);
        SeedPriceList(ownCustomer.Id, "RevisionRequested", lines: [(service.Id, "Ngày", 700_000m, null)]);
        SeedPriceList(ownCustomer.Id, "Rejected", lines: [(service.Id, "Ngày", 700_000m, null)]);
        var approved = SeedPriceList(ownCustomer.Id, "Approved", effectiveFrom: DateTimeOffset.UtcNow.AddDays(50), effectiveTo: DateTimeOffset.UtcNow.AddDays(90), lines: [(service.Id, "Ngày", 700_000m, null)]);
        SeedPriceList(otherCustomer.Id, "Active", lines: [(service.Id, "Ngày", 999_000m, null)]);

        var (email, _) = await CreateActiveAccountAsync(ownTaxCode);
        var login = await LoginPortalAsync(email);
        var portal = PortalClient(login.AccessToken);

        var response = await portal.GetAsync($"/api/v1/customer-portal/price-lists?includeHistory=true&customerId={otherCustomer.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var list = await response.Content.ReadFromJsonAsync<List<PortalPriceListItemDto>>();
        Assert.NotNull(list);
        Assert.Equal([active.Id, approved.Id, superseded.Id, expired.Id], list.Select(x => x.Id).ToArray());
        Assert.Equal(["Active", "Approved", "Superseded", "Expired"], list.Select(x => x.Status).ToArray());
        Assert.Equal([true, false, false, false], list.Select(x => x.IsCurrent).ToArray());
    }

    [Fact]
    public async Task Active_price_list_past_effective_to_is_classified_as_expired_history()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var service = SeedService("DV-EXP", "Vận hành cẩu", CatalogSeed.Groups[3].Id, "Giờ");

        var overdueActive = SeedPriceList(
            customer.Id,
            "Active",
            versionNumber: 1,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-30),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(-1),
            lines: [(service.Id, "Giờ", 1_200_000m, null)]);

        var (email, _) = await CreateActiveAccountAsync(taxCode);
        var login = await LoginPortalAsync(email);
        var portal = PortalClient(login.AccessToken);

        var activeOnlyResponse = await portal.GetAsync("/api/v1/customer-portal/price-lists");
        Assert.Equal(HttpStatusCode.OK, activeOnlyResponse.StatusCode);
        var activeOnly = await activeOnlyResponse.Content.ReadFromJsonAsync<List<PortalPriceListItemDto>>();
        Assert.NotNull(activeOnly);
        Assert.Empty(activeOnly);

        var withHistoryResponse = await portal.GetAsync("/api/v1/customer-portal/price-lists?includeHistory=true");
        Assert.Equal(HttpStatusCode.OK, withHistoryResponse.StatusCode);
        var withHistory = await withHistoryResponse.Content.ReadFromJsonAsync<List<PortalPriceListItemDto>>();
        var entry = Assert.Single(withHistory!);
        Assert.Equal(overdueActive.Id, entry.Id);
        Assert.Equal("Expired", entry.Status);
        Assert.False(entry.IsCurrent);
    }

    [Fact]
    public async Task Active_price_list_ending_today_or_without_effective_to_remains_active()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var service = SeedService("DV-BND", "Bốc xếp container", CatalogSeed.Groups[2].Id, "Container");
        var todayUtcStart = new DateTimeOffset(DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

        var endsToday = SeedPriceList(
            customer.Id,
            "Active",
            versionNumber: 1,
            effectiveFrom: todayUtcStart.AddDays(-10),
            effectiveTo: todayUtcStart,
            lines: [(service.Id, "Container", 800_000m, null)]);
        var openEnded = SeedPriceList(
            customer.Id,
            "Active",
            versionNumber: 1,
            effectiveFrom: todayUtcStart.AddDays(-20),
            noEffectiveTo: true,
            lines: [(service.Id, "Container", 850_000m, null)]);

        var (email, _) = await CreateActiveAccountAsync(taxCode);
        var login = await LoginPortalAsync(email);
        var portal = PortalClient(login.AccessToken);

        var response = await portal.GetAsync("/api/v1/customer-portal/price-lists");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var list = await response.Content.ReadFromJsonAsync<List<PortalPriceListItemDto>>();
        Assert.NotNull(list);
        Assert.Equal(2, list.Count);

        var todayItem = Assert.Single(list, x => x.Id == endsToday.Id);
        Assert.Equal("Active", todayItem.Status);
        Assert.True(todayItem.IsCurrent);
        Assert.Equal(endsToday.EffectiveFrom, todayItem.EffectiveFrom);
        Assert.Equal(endsToday.EffectiveTo, todayItem.EffectiveTo);

        var openEndedItem = Assert.Single(list, x => x.Id == openEnded.Id);
        Assert.Equal("Active", openEndedItem.Status);
        Assert.True(openEndedItem.IsCurrent);
        Assert.Equal(openEnded.EffectiveFrom, openEndedItem.EffectiveFrom);
        Assert.Null(openEndedItem.EffectiveTo);
    }

    [Fact]
    public async Task Version_history_returns_visible_chain_from_any_version_and_excludes_draft_child()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var service = SeedService("DV-VER", "Vận chuyển nội địa", CatalogSeed.Groups[0].Id, "Tấn");

        var v1 = SeedPriceList(
            customer.Id,
            "Superseded",
            versionNumber: 1,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-90),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(-61),
            lines: [(service.Id, "Tấn", 100_000m, null)]);
        var v2 = SeedPriceList(
            customer.Id,
            "Superseded",
            versionNumber: 2,
            previousVersionId: v1.Id,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-60),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(-31),
            lines: [(service.Id, "Tấn", 120_000m, null)]);
        var v3 = SeedPriceList(
            customer.Id,
            "Active",
            versionNumber: 3,
            previousVersionId: v2.Id,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-30),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(30),
            lines: [(service.Id, "Tấn", 140_000m, null)]);
        SeedPriceList(
            customer.Id,
            "Draft",
            versionNumber: 4,
            previousVersionId: v3.Id,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(31),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(90),
            lines: [(service.Id, "Tấn", 160_000m, null)]);

        var (email, _) = await CreateActiveAccountAsync(taxCode);
        var login = await LoginPortalAsync(email);
        var portal = PortalClient(login.AccessToken);

        foreach (var targetId in new[] { v3.Id, v1.Id })
        {
            var response = await portal.GetAsync($"/api/v1/customer-portal/price-lists/{targetId}/versions");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var history = await response.Content.ReadFromJsonAsync<PortalPriceListVersionsDto>();
            Assert.NotNull(history);
            Assert.Equal(targetId, history.PriceListId);
            Assert.True(history.HasHistory);
            Assert.Equal([v3.Id, v2.Id, v1.Id], history.Versions.Select(x => x.Id).ToArray());
            Assert.Equal([3, 2, 1], history.Versions.Select(x => x.VersionNumber).ToArray());
            Assert.True(history.Versions[0].IsCurrent);
            Assert.Equal("Active", history.Versions[0].Status);
            Assert.False(history.Versions[1].IsCurrent);
            Assert.Equal("Superseded", history.Versions[1].Status);
            Assert.False(history.Versions[2].IsCurrent);
            Assert.Equal("Superseded", history.Versions[2].Status);
        }
    }

    [Fact]
    public async Task Version_history_returns_has_history_false_for_standalone_price_list()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var service = SeedService("DV-ONE", "Lưu kho lạnh", CatalogSeed.Groups[1].Id, "Ngày");
        var v1 = SeedPriceList(
            customer.Id,
            "Active",
            versionNumber: 1,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-5),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(25),
            lines: [(service.Id, "Ngày", 300_000m, null)]);

        var (email, _) = await CreateActiveAccountAsync(taxCode);
        var login = await LoginPortalAsync(email);
        var portal = PortalClient(login.AccessToken);

        var response = await portal.GetAsync($"/api/v1/customer-portal/price-lists/{v1.Id}/versions");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var history = await response.Content.ReadFromJsonAsync<PortalPriceListVersionsDto>();
        Assert.NotNull(history);
        Assert.False(history.HasHistory);
        var only = Assert.Single(history.Versions);
        Assert.Equal(v1.Id, only.Id);
        Assert.True(only.IsCurrent);
    }

    [Fact]
    public async Task Detail_returns_previous_unit_price_hides_internal_fields_and_does_not_mutate_db()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var service = SeedService("DV-DET", "Bốc xếp tàu", CatalogSeed.Groups[2].Id, "Tấn");

        var v1 = SeedPriceList(
            customer.Id,
            "Superseded",
            versionNumber: 1,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-40),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(-11),
            lines: [(service.Id, "Tấn", 250_000m, "Bản cũ")]);
        var v2 = SeedPriceList(
            customer.Id,
            "Active",
            versionNumber: 2,
            previousVersionId: v1.Id,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-10),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(20),
            lines: [(service.Id, "Tấn", 280_000m, "Bản mới")]);

        var (email, _) = await CreateActiveAccountAsync(taxCode);
        var login = await LoginPortalAsync(email);
        var portal = PortalClient(login.AccessToken);

        var v2Response = await portal.GetAsync($"/api/v1/customer-portal/price-lists/{v2.Id}");
        Assert.Equal(HttpStatusCode.OK, v2Response.StatusCode);
        var rawJson = await v2Response.Content.ReadAsStringAsync();
        using (var doc = JsonDocument.Parse(rawJson))
        {
            Assert.False(doc.RootElement.TryGetProperty("attachments", out _));
            Assert.False(doc.RootElement.TryGetProperty("createdBy", out _));
            Assert.False(doc.RootElement.TryGetProperty("ownerId", out _));
        }

        var v2Detail = JsonSerializer.Deserialize<PortalPriceListDetailDto>(rawJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(v2Detail);
        Assert.Equal(v1.Id, v2Detail.PreviousVersionId);
        Assert.Equal(v1.Code, v2Detail.PreviousVersionCode);
        Assert.Equal(1, v2Detail.PreviousVersionNumber);
        Assert.Equal(v2.EffectiveFrom, v2Detail.EffectiveFrom, TimeSpan.FromMilliseconds(1));
        Assert.Equal(v2.EffectiveTo!.Value, v2Detail.EffectiveTo!.Value, TimeSpan.FromMilliseconds(1));
        Assert.True(v2Detail.HasHistory);
        var v2Line = Assert.Single(v2Detail.Lines);
        Assert.Equal("280000.00", v2Line.UnitPrice);
        Assert.Equal("250000.00", v2Line.PreviousUnitPrice);

        var v1Detail = await (await portal.GetAsync($"/api/v1/customer-portal/price-lists/{v1.Id}"))
            .Content.ReadFromJsonAsync<PortalPriceListDetailDto>();
        Assert.NotNull(v1Detail);
        Assert.Equal("Superseded", v1Detail.Status);
        Assert.False(v1Detail.IsCurrent);
        Assert.Equal(v1.EffectiveFrom, v1Detail.EffectiveFrom, TimeSpan.FromMilliseconds(1));
        Assert.Equal(v1.EffectiveTo!.Value, v1Detail.EffectiveTo!.Value, TimeSpan.FromMilliseconds(1));
        Assert.Null(Assert.Single(v1Detail.Lines).PreviousUnitPrice);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var dbV2 = await db.Set<PriceList>().AsNoTracking().SingleAsync(x => x.Id == v2.Id);
        Assert.Equal(v2.Version, dbV2.Version);
        Assert.Equal(v2.UpdatedAt, dbV2.UpdatedAt);
    }

    [Fact]
    public async Task Detail_and_versions_return_404_for_other_customer_internal_status_or_unknown_id()
    {
        var ownTaxCode = NextTaxCode();
        var ownCustomer = SeedCustomer(ownTaxCode);
        var otherCustomer = SeedCustomer(NextTaxCode());
        var service = SeedService("DV-404", "Dịch vụ bảo mật", CatalogSeed.Groups[0].Id, "Chuyến");

        var otherActive = SeedPriceList(otherCustomer.Id, "Active", lines: [(service.Id, "Chuyến", 100_000m, null)]);
        var ownDraft = SeedPriceList(ownCustomer.Id, "Draft", lines: [(service.Id, "Chuyến", 100_000m, null)]);
        var ownPending = SeedPriceList(ownCustomer.Id, "PendingApproval", lines: [(service.Id, "Chuyến", 100_000m, null)]);
        var ownRevisionRequested = SeedPriceList(ownCustomer.Id, "RevisionRequested", lines: [(service.Id, "Chuyến", 100_000m, null)]);
        var ownRejected = SeedPriceList(ownCustomer.Id, "Rejected", lines: [(service.Id, "Chuyến", 100_000m, null)]);
        var ownApproved = SeedPriceList(ownCustomer.Id, "Approved", effectiveFrom: DateTimeOffset.UtcNow.AddDays(5), effectiveTo: DateTimeOffset.UtcNow.AddDays(30), lines: [(service.Id, "Chuyến", 100_000m, null)]);

        var (email, _) = await CreateActiveAccountAsync(ownTaxCode);
        var login = await LoginPortalAsync(email);
        var portal = PortalClient(login.AccessToken);

        foreach (var hiddenId in new[] { otherActive.Id, ownDraft.Id, ownPending.Id, ownRevisionRequested.Id, ownRejected.Id, Guid.NewGuid() })
        {
            var detailRes = await portal.GetAsync($"/api/v1/customer-portal/price-lists/{hiddenId}");
            Assert.Equal(HttpStatusCode.NotFound, detailRes.StatusCode);
            var detailError = await detailRes.Content.ReadFromJsonAsync<ErrorResponse>();
            Assert.Equal("customer_portal.price_list_not_found", detailError?.Code);

            var versionsRes = await portal.GetAsync($"/api/v1/customer-portal/price-lists/{hiddenId}/versions");
            Assert.Equal(HttpStatusCode.NotFound, versionsRes.StatusCode);
            var versionsError = await versionsRes.Content.ReadFromJsonAsync<ErrorResponse>();
            Assert.Equal("customer_portal.price_list_not_found", versionsError?.Code);
        }

        // Bảng giá Đã duyệt xem được ngay, chưa phải bảng giá hiện hành.
        var approvedRes = await portal.GetAsync($"/api/v1/customer-portal/price-lists/{ownApproved.Id}");
        Assert.Equal(HttpStatusCode.OK, approvedRes.StatusCode);
        var approvedDetail = await approvedRes.Content.ReadFromJsonAsync<PortalPriceListDetailDto>();
        Assert.Equal("Approved", approvedDetail?.Status);
        Assert.False(approvedDetail?.IsCurrent);
    }

    [Fact]
    public async Task Filters_by_contract_and_service_group_and_handles_empty_or_foreign_contract()
    {
        var ownTaxCode = NextTaxCode();
        var ownCustomer = SeedCustomer(ownTaxCode);
        var otherCustomer = SeedCustomer(NextTaxCode());
        var contractA = SeedContract(ownCustomer.Id, ContractStatus.Active);
        var contractB = SeedContract(ownCustomer.Id, ContractStatus.Active);
        var foreignContract = SeedContract(otherCustomer.Id, ContractStatus.Active);
        var transportService = SeedService("DV-TR", "Vận tải", CatalogSeed.Groups[0].Id, "Chuyến");
        var storageService = SeedService("DV-ST", "Lưu kho", CatalogSeed.Groups[1].Id, "Ngày");
        var handlingService = SeedService("DV-HD", "Bốc xếp hàng hóa", CatalogSeed.Groups[2].Id, "Tấn");

        var (email, _) = await CreateActiveAccountAsync(ownTaxCode);
        var login = await LoginPortalAsync(email);
        var portal = PortalClient(login.AccessToken);

        // UC-57 A1: chưa có bảng giá nào -> trả mảng rỗng
        var emptyRes = await portal.GetAsync("/api/v1/customer-portal/price-lists?includeHistory=true");
        Assert.Equal(HttpStatusCode.OK, emptyRes.StatusCode);
        Assert.Empty((await emptyRes.Content.ReadFromJsonAsync<List<PortalPriceListItemDto>>())!);

        var priceA = SeedPriceList(
            ownCustomer.Id,
            "Active",
            contractId: contractA.Id,
            serviceGroupId: CatalogSeed.Groups[0].Id,
            lines: [(transportService.Id, "Chuyến", 1_000_000m, null)]);
        var priceB = SeedPriceList(
            ownCustomer.Id,
            "Superseded",
            contractId: contractB.Id,
            serviceGroupId: CatalogSeed.Groups[1].Id,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-40),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(-5),
            lines: [(storageService.Id, "Ngày", 200_000m, null)]);
        var generalPriceList = SeedPriceList(
            ownCustomer.Id,
            "Active",
            serviceGroupId: null,
            lines: [(handlingService.Id, "Tấn", 350_000m, null)]);

        var byContract = await (await portal.GetAsync($"/api/v1/customer-portal/price-lists?includeHistory=true&contractId={contractA.Id}"))
            .Content.ReadFromJsonAsync<List<PortalPriceListItemDto>>();
        Assert.NotNull(byContract);
        Assert.Equal(2, byContract.Count);
        Assert.Contains(byContract, x => x.Id == priceA.Id);
        Assert.Contains(byContract, x => x.Id == generalPriceList.Id);
        Assert.DoesNotContain(byContract, x => x.Id == priceB.Id);

        var byContractAndLineGroup = await (await portal.GetAsync($"/api/v1/customer-portal/price-lists?includeHistory=true&contractId={contractA.Id}&serviceGroupId={CatalogSeed.Groups[2].Id}"))
            .Content.ReadFromJsonAsync<List<PortalPriceListItemDto>>();
        Assert.Equal(generalPriceList.Id, Assert.Single(byContractAndLineGroup!).Id);

        var byGroup = await (await portal.GetAsync($"/api/v1/customer-portal/price-lists?includeHistory=true&serviceGroupId={CatalogSeed.Groups[1].Id}"))
            .Content.ReadFromJsonAsync<List<PortalPriceListItemDto>>();
        Assert.Equal(priceB.Id, Assert.Single(byGroup!).Id);

        // Bảng giá chung (ServiceGroupId == null) vẫn phải khớp bộ lọc serviceGroupId theo nhóm của dịch vụ trong dòng giá
        var byLineGroup = await (await portal.GetAsync($"/api/v1/customer-portal/price-lists?includeHistory=true&serviceGroupId={CatalogSeed.Groups[2].Id}"))
            .Content.ReadFromJsonAsync<List<PortalPriceListItemDto>>();
        var matchedGeneral = Assert.Single(byLineGroup!);
        Assert.Equal(generalPriceList.Id, matchedGeneral.Id);
        var matchedLine = Assert.Single(matchedGeneral.Lines);
        Assert.Equal(CatalogSeed.Groups[2].Id, matchedLine.ServiceGroupId);
        Assert.Equal(CatalogSeed.Groups[2].Name, matchedLine.ServiceGroupName);

        var byForeignContract = await (await portal.GetAsync($"/api/v1/customer-portal/price-lists?includeHistory=true&contractId={foreignContract.Id}"))
            .Content.ReadFromJsonAsync<List<PortalPriceListItemDto>>();
        Assert.Empty(byForeignContract!);

        var byUnknownContract = await (await portal.GetAsync($"/api/v1/customer-portal/price-lists?includeHistory=true&contractId={Guid.NewGuid()}"))
            .Content.ReadFromJsonAsync<List<PortalPriceListItemDto>>();
        Assert.Empty(byUnknownContract!);
    }

    // ---------- Helpers ----------

    private static string UniqueEmail() => $"kh-bg-{Guid.NewGuid():N}@example.com";

    private static string NextTaxCode()
    {
        var sequence = Interlocked.Increment(ref _taxCodeSequence) % 1_000_000_000;
        return (8_000_000_000 + sequence).ToString();
    }

    private static string TokenFrom(string? activationUrl)
    {
        Assert.False(string.IsNullOrWhiteSpace(activationUrl));
        const string marker = "token=";
        var index = activationUrl!.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(index >= 0, $"Đường dẫn kích hoạt thiếu tham số token: {activationUrl}");
        return Uri.UnescapeDataString(activationUrl[(index + marker.Length)..]);
    }

    private async Task<(string Email, Guid AccountId)> CreateActiveAccountAsync(string? taxCode = null)
    {
        var client = api.CreateClient();
        var email = UniqueEmail();
        var registerRes = await client.PostAsJsonAsync(
            "/api/v1/customer-portal/accounts",
            new RegisterCustomerAccountInput(
                Email: email,
                Password: Password,
                ConfirmPassword: Password,
                CompanyName: "Công ty TNHH Khách Hàng Bảng Giá",
                TaxCode: taxCode ?? NextTaxCode(),
                Phone: "0901234567",
                ContactName: "Nguyễn Thị Khách"));
        registerRes.EnsureSuccessStatusCode();
        var registered = await registerRes.Content.ReadFromJsonAsync<RegisterResponse>();

        var activateRes = await client.PostAsJsonAsync(
            "/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(TokenFrom(registered!.ActivationUrl)));
        activateRes.EnsureSuccessStatusCode();
        return (email, registered.Id);
    }

    private async Task<CustomerLoginResponse> LoginPortalAsync(string email)
    {
        var res = await api.CreateClient().PostAsJsonAsync(
            "/api/v1/customer-portal/auth/login",
            new CustomerLoginRequest(email, Password));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<CustomerLoginResponse>())!;
    }

    private HttpClient PortalClient(string accessToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private Customer SeedCustomer(string taxCode)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            Name = "Khách hàng " + taxCode,
            TaxCode = taxCode,
            Address = "TP. Hồ Chí Minh",
            Representative = "Nguyễn Văn Đại Diện",
            ContactPerson = "Nguyễn Văn Liên Hệ",
            Phone = "0901234567"
        };
        db.Add(customer);
        db.SaveChanges();
        return customer;
    }

    private Contract SeedContract(Guid customerId, ContractStatus status)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"HD-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            CustomerId = customerId,
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Name = "Hợp đồng dịch vụ " + Guid.NewGuid().ToString("N")[..4],
            Status = status,
            CreatedBy = IdentitySeed.Users.Admin.Id
        };
        db.Add(contract);
        db.SaveChanges();
        return contract;
    }

    private Service SeedService(string codePrefix, string name, Guid serviceGroupId, string unitName)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var unit = db.Set<UnitOfMeasure>().FirstOrDefault(u => u.Name == unitName);
        if (unit is null)
        {
            unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = unitName };
            db.Add(unit);
        }

        var taxRate = db.Set<TaxRate>().FirstOrDefault();
        if (taxRate is null)
        {
            taxRate = new TaxRate { Id = Guid.NewGuid(), Name = "VAT 8%", Rate = 0.08m };
            db.Add(taxRate);
        }

        var service = new Service
        {
            Id = Guid.NewGuid(),
            Code = $"{codePrefix}-{Guid.NewGuid():N}"[..14].ToUpperInvariant(),
            Name = name,
            ServiceGroupId = serviceGroupId,
            UnitOfMeasureId = unit.Id,
            TaxRateId = taxRate.Id,
            Status = "Active"
        };
        db.Add(service);
        db.SaveChanges();
        return service;
    }

    private PriceList SeedPriceList(
        Guid customerId,
        string status,
        int versionNumber = 1,
        Guid? previousVersionId = null,
        Guid? contractId = null,
        Guid? serviceGroupId = null,
        DateTimeOffset? effectiveFrom = null,
        DateTimeOffset? effectiveTo = null,
        bool noEffectiveTo = false,
        string? note = null,
        IReadOnlyList<(Guid ServiceId, string Unit, decimal UnitPrice, string? Note)>? lines = null)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var priceList = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = $"BG-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            CustomerId = customerId,
            ContractId = contractId,
            ServiceGroupId = serviceGroupId,
            DocumentTypeId = DocumentTypeSeed.PriceList.Id,
            VersionNumber = versionNumber,
            PreviousVersionId = previousVersionId,
            EffectiveFrom = effectiveFrom ?? DateTimeOffset.UtcNow.AddDays(-5),
            EffectiveTo = noEffectiveTo ? null : (effectiveTo ?? DateTimeOffset.UtcNow.AddDays(30)),
            Status = status,
            Note = note,
            CreatedBy = IdentitySeed.Users.Admin.Id
        };
        db.Add(priceList);

        if (lines is not null)
        {
            foreach (var line in lines)
            {
                db.Add(new PriceListLine
                {
                    Id = Guid.NewGuid(),
                    PriceListId = priceList.Id,
                    ServiceId = line.ServiceId,
                    Unit = line.Unit,
                    UnitPrice = line.UnitPrice,
                    Note = line.Note
                });
            }
        }

        db.SaveChanges();
        return priceList;
    }
}
