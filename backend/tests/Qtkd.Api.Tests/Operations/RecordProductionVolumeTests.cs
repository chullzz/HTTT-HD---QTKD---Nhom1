using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Operations;

/// <summary>Nhập tay sản lượng (UC-33, PB-35, TASK-83): mỗi ô nghiệm thu có test riêng.</summary>
[Collection(ApiCollection.Name)]
public class RecordProductionVolumeTests(ApiFactory api)
{
    // Ô nghiệm thu: "Nhập được hợp đồng, kỳ, dịch vụ, số lượng, chứng từ".
    [Fact]
    public async Task Records_volume_for_active_contract_period_service_quantity_and_document()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var volume = body.GetProperty("volume");
        Assert.Equal(f.ServiceCode, volume.GetProperty("serviceCode").GetString());
        Assert.Equal(12.5m, volume.GetProperty("quantity").GetDecimal());
        Assert.Equal("Container", volume.GetProperty("unit").GetString());
        Assert.Equal("CT-001", volume.GetProperty("documentNumber").GetString());
        Assert.False(body.GetProperty("reconciliationReset").GetBoolean());

        var saved = Assert.Single(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
        Assert.Equal(12.5m, saved.Quantity);
        Assert.Equal("Container", saved.Unit);
        Assert.Equal(IdentitySeed.Users.MinhHoang.Id, saved.CreatedBy);

        var period = await ProductionVolumeFixture.PeriodAsync(api, f.ContractId);
        Assert.NotNull(period);
        Assert.False(period.IsLocked);
        Assert.Equal(ReconciliationStatuses.PendingReconciliation, period.ReconciliationStatus);
        Assert.Equal(new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero), period.PeriodStart);
    }

    [Fact]
    public async Task Unit_comes_from_the_service_catalog_not_from_the_client()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        using var form = ProductionVolumeFixture.ManualForm(f);
        form.Add(new StringContent("Tấn giả mạo"), "Unit");

        using var response = await ProductionVolumeFixture.RecordAsync(client, form, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("Container", Assert.Single(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId)).Unit);
    }

    [Fact]
    public async Task Records_a_voucher_attachment_with_the_volume()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        using var form = ProductionVolumeFixture.ManualForm(f);
        form.Add(new ByteArrayContent("%PDF-1.4 test"u8.ToArray()), "Files", "chung-tu.pdf");

        using var response = await ProductionVolumeFixture.RecordAsync(client, form, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var attachments = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("volume").GetProperty("attachments");
        Assert.Equal("chung-tu.pdf", Assert.Single(attachments.EnumerateArray()).GetProperty("fileName").GetString());
    }

    [Fact]
    public async Task Rejects_a_voucher_attachment_with_a_disallowed_extension()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        using var form = ProductionVolumeFixture.ManualForm(f);
        form.Add(new ByteArrayContent("MZ"u8.ToArray()), "Files", "virus.exe");

        using var response = await ProductionVolumeFixture.RecordAsync(client, form, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("files", out _));
        Assert.Empty(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    // Ô nghiệm thu: "Chỉ nhập cho hợp đồng đang hiệu lực trong kỳ".
    [Theory]
    [InlineData(ContractStatus.Draft)]
    [InlineData(ContractStatus.Approved)]
    [InlineData(ContractStatus.Expired)]
    [InlineData(ContractStatus.Cancelled)]
    public async Task Rejects_a_contract_that_is_not_active(ContractStatus status)
    {
        var f = await ProductionVolumeFixture.CreateAsync(api, status);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("ContractNotActiveInPeriod", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString());
        Assert.Empty(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Rejects_a_period_that_does_not_overlap_the_contract_term()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.RecordAsync(
            client,
            ProductionVolumeFixture.ManualForm(f, occurrence: "2028-01-10", start: "2028-01-01", end: "2028-01-31"),
            Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("ContractNotActiveInPeriod", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Rejects_an_occurrence_date_outside_the_contract_term_even_when_inside_the_period()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        // Kỳ 15/12/2027 - 15/01/2028 giao với hợp đồng (hết hạn 31/12/2027); ngày 05/01/2028 thuộc kỳ nhưng ngoài hạn hợp đồng.
        using var response = await ProductionVolumeFixture.RecordAsync(
            client,
            ProductionVolumeFixture.ManualForm(f, occurrence: "2028-01-05", start: "2027-12-15", end: "2028-01-15"),
            Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("occurrenceDate", out _));
    }

    [Fact]
    public async Task Rejects_a_locked_period_and_points_to_post_lock_adjustment()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        await ProductionVolumeFixture.SeedPeriodAsync(api, f.ContractId, locked: true);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PeriodLocked", body.GetProperty("reason").GetString());
        Assert.Equal("AdjustLockedVolume", body.GetProperty("suggestion").GetString());
        Assert.Empty(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Theory]
    [InlineData("2027-03-01", "2027-03-30")]
    [InlineData("2027-03-02", "2027-03-31")]
    [InlineData("2027-02-15", "2027-03-10")]
    [InlineData("2027-03-31", "2027-04-30")]
    [InlineData("2027-01-01", "2027-12-31")]
    public async Task Rejects_a_range_that_overlaps_a_locked_period(string start, string end)
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        await ProductionVolumeFixture.SeedPeriodAsync(api, f.ContractId, locked: true);
        using var client = ProductionVolumeFixture.Operator(api);
        var day = start == "2027-03-31" ? "2027-03-31" : "2027-03-10";

        using var response = await ProductionVolumeFixture.RecordAsync(
            client, ProductionVolumeFixture.ManualForm(f, occurrence: day, start: start, end: end), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PeriodLocked", body.GetProperty("reason").GetString());
        Assert.Contains("01/03/2027 - 31/03/2027", body.GetProperty("detail").GetString());
        Assert.Single(await ProductionVolumeFixture.PeriodsAsync(api, f.ContractId));
        Assert.Empty(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Rejects_a_range_that_overlaps_an_open_period_and_names_that_period()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        await ProductionVolumeFixture.SeedPeriodAsync(api, f.ContractId);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.RecordAsync(
            client, ProductionVolumeFixture.ManualForm(f, end: "2027-03-30"), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PeriodOverlap", body.GetProperty("reason").GetString());
        Assert.Contains("Kỳ 03/2027", body.GetProperty("detail").GetString());
        Assert.Single(await ProductionVolumeFixture.PeriodsAsync(api, f.ContractId));
        Assert.Empty(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Accepts_a_period_adjacent_to_a_locked_one()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        await ProductionVolumeFixture.SeedPeriodAsync(api, f.ContractId, locked: true);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.RecordAsync(
            client,
            ProductionVolumeFixture.ManualForm(f, occurrence: "2027-04-01", start: "2027-04-01", end: "2027-04-30"),
            Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(2, (await ProductionVolumeFixture.PeriodsAsync(api, f.ContractId)).Count);
    }

    [Fact]
    public async Task Concurrent_submits_for_overlapping_ranges_create_a_single_period()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        string[] ends = ["2027-03-28", "2027-03-29", "2027-03-30", "2027-03-31"];

        var responses = await Task.WhenAll(ends.Select(end =>
            ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f, end: end), Guid.NewGuid())));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Single(await ProductionVolumeFixture.PeriodsAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Period_context_rejects_a_range_that_overlaps_another_period()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        await ProductionVolumeFixture.SeedPeriodAsync(api, f.ContractId);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await client.GetAsync(
            $"/api/v1/production-periods/context?contractId={f.ContractId}&periodStart=2027-03-15&periodEnd=2027-04-15");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PeriodOverlap", body.GetProperty("reason").GetString());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("abc")]
    [InlineData("1.23456")]
    [InlineData(null)]
    public async Task Rejects_a_quantity_that_is_not_a_positive_number(string? quantity)
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f, quantity: quantity), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("quantity", out _));
    }

    [Theory]
    [InlineData(null, "2027-03-10", "documentNumber")]
    [InlineData("CT-1", null, "occurrenceDate")]
    [InlineData("CT-1", "2027-02-28", "occurrenceDate")]
    [InlineData("CT-1", "2027-04-01", "occurrenceDate")]
    [InlineData("CT-1", "10/03/2027x", "occurrenceDate")]
    public async Task Rejects_missing_or_out_of_period_fields(string? documentNumber, string? occurrence, string field)
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.RecordAsync(
            client, ProductionVolumeFixture.ManualForm(f, occurrence: occurrence, documentNumber: documentNumber), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty(field, out _));
        Assert.Empty(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Accepts_boundary_dates_of_the_period_and_shares_one_period()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var first = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f, occurrence: ProductionVolumeFixture.PeriodStart), Guid.NewGuid());
        using var last = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f, occurrence: ProductionVolumeFixture.PeriodEnd), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, last.StatusCode);
        var volumes = await ProductionVolumeFixture.VolumesAsync(api, f.ContractId);
        Assert.Equal(2, volumes.Count);
        Assert.Single(volumes.Select(v => v.PeriodId).Distinct());
    }

    [Fact]
    public async Task Rejects_a_service_that_is_no_longer_in_use()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        Guid inactiveId;
        using (var scope = api.Services.CreateScope())
        {
            inactiveId = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Service>()
                .Where(s => s.Code == f.InactiveServiceCode).Select(s => s.Id).SingleAsync();
        }

        using var client = ProductionVolumeFixture.Operator(api);
        using var response = await ProductionVolumeFixture.RecordAsync(
            client, ProductionVolumeFixture.ManualForm(f, serviceId: inactiveId.ToString()), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("serviceId", out _));
    }

    [Fact]
    public async Task Unknown_contract_is_not_found()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        using var form = ProductionVolumeFixture.ManualForm(f with { ContractId = Guid.NewGuid() });

        using var response = await ProductionVolumeFixture.RecordAsync(client, form, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // Chống double submit (đề bài mục 5.5).
    [Fact]
    public async Task Retrying_with_the_same_key_returns_the_first_result_without_a_duplicate()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        var key = Guid.NewGuid();

        using var first = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), key);
        using var retry = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var firstId = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("volume").GetProperty("id").GetGuid();
        var retryId = (await retry.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("volume").GetProperty("id").GetGuid();
        Assert.Equal(firstId, retryId);
        Assert.Single(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Retry_still_succeeds_after_the_period_was_locked()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        var key = Guid.NewGuid();
        using var first = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), key);
        using (var scope = api.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<ProductionPeriod>()
                .Where(p => p.ContractId == f.ContractId).ExecuteUpdateAsync(p => p.SetProperty(x => x.IsLocked, true));
        }

        using var retry = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), key);

        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Single(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Reusing_a_key_for_different_content_is_a_conflict()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        var key = Guid.NewGuid();
        using var first = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), key);

        using var other = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f, quantity: "99"), key);

        Assert.Equal(HttpStatusCode.Conflict, other.StatusCode);
        Assert.Single(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Concurrent_submits_with_the_same_key_create_one_volume()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        var key = Guid.NewGuid();
        using var client = ProductionVolumeFixture.Operator(api);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), key)));

        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK, r.StatusCode.ToString()));
        Assert.Single(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Concurrent_submits_for_a_new_period_create_a_single_period()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), Guid.NewGuid())));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Equal(4, (await ProductionVolumeFixture.VolumesAsync(api, f.ContractId)).Count);
        Assert.NotNull(await ProductionVolumeFixture.PeriodAsync(api, f.ContractId));
    }

    [Fact]
    public async Task Missing_idempotency_key_is_rejected()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), key: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    // UC-33 A8.
    [Theory]
    [InlineData(ReconciliationStatuses.PendingCustomerReconciliation, true)]
    [InlineData(ReconciliationStatuses.Agreed, true)]
    [InlineData(ReconciliationStatuses.PendingReconciliation, false)]
    [InlineData(ReconciliationStatuses.PendingReReconciliation, false)]
    public async Task Adding_volume_resets_reconciliation_only_after_the_statement_was_sent_or_agreed(string status, bool expectedReset)
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        await ProductionVolumeFixture.SeedPeriodAsync(api, f.ContractId, status: status);
        using var client = ProductionVolumeFixture.Operator(api);

        using var response = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expectedReset, body.GetProperty("reconciliationReset").GetBoolean());
        var period = await ProductionVolumeFixture.PeriodAsync(api, f.ContractId);
        Assert.Equal(expectedReset ? ReconciliationStatuses.PendingReReconciliation : status, period!.ReconciliationStatus);
        Assert.Equal(expectedReset ? 1 : 0, JsonDocument.Parse(period.ReconciliationLog).RootElement.GetArrayLength());
    }

    [Fact]
    public async Task Records_one_audit_log_for_the_volume()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        using var response = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), Guid.NewGuid());
        var volumeId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("volume").GetProperty("id").GetGuid();

        using var scope = api.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>()
            .Where(l => l.EntityId == volumeId).ToListAsync();

        var log = Assert.Single(logs);
        Assert.Equal("CreateProductionVolume", log.Action);
        Assert.Equal(IdentitySeed.Users.MinhHoang.Id, log.UserId);
    }

    // Quyền.
    [Fact]
    public async Task Staff_without_the_import_permission_cannot_record_volume()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        using var response = await ProductionVolumeFixture.RecordAsync(sales, ProductionVolumeFixture.ManualForm(f), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await ProductionVolumeFixture.VolumesAsync(api, f.ContractId));
    }

    // Tra cứu cho biểu mẫu.
    [Fact]
    public async Task Lookups_list_only_active_root_contracts()
    {
        var active = await ProductionVolumeFixture.CreateAsync(api);
        var draft = await ProductionVolumeFixture.CreateAsync(api, ContractStatus.Draft);
        using var client = ProductionVolumeFixture.Operator(api);

        var lookups = await client.GetFromJsonAsync<JsonElement>("/api/v1/production-volumes/lookups");

        var ids = lookups.GetProperty("contracts").EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(active.ContractId, ids);
        Assert.DoesNotContain(draft.ContractId, ids);
    }

    [Fact]
    public async Task Period_context_lists_active_services_and_flags_those_in_an_active_price_list()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var priceList = new PriceList
            {
                Id = Guid.NewGuid(),
                Code = "BG-" + Guid.NewGuid().ToString("N")[..10],
                ContractId = f.ContractId,
                DocumentTypeId = DocumentTypeSeed.PriceList.Id,
                EffectiveFrom = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
                EffectiveTo = new DateTimeOffset(2027, 12, 31, 0, 0, 0, TimeSpan.Zero),
                Status = "Active",
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
            };
            db.Add(priceList);
            db.Add(new PriceListLine { Id = Guid.NewGuid(), PriceListId = priceList.Id, ServiceId = f.ServiceId, Unit = "Container", UnitPrice = 10 });
            await db.SaveChangesAsync();
        }

        using var client = ProductionVolumeFixture.Operator(api);
        var context = await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/production-periods/context?contractId={f.ContractId}&periodStart={ProductionVolumeFixture.PeriodStart}&periodEnd={ProductionVolumeFixture.PeriodEnd}");

        var services = context.GetProperty("services").EnumerateArray().ToList();
        Assert.DoesNotContain(services, s => s.GetProperty("code").GetString() == f.InactiveServiceCode);
        Assert.True(services.Single(s => s.GetProperty("code").GetString() == f.ServiceCode).GetProperty("inPriceList").GetBoolean());
        Assert.False(services.Single(s => s.GetProperty("code").GetString() == f.SecondServiceCode).GetProperty("inPriceList").GetBoolean());
        Assert.True(services[0].GetProperty("inPriceList").GetBoolean(), "Dịch vụ thuộc Bảng giá phải đứng đầu danh sách.");
    }

    [Fact]
    public async Task Period_context_reports_inactive_contract_and_locked_period()
    {
        var draft = await ProductionVolumeFixture.CreateAsync(api, ContractStatus.Draft);
        var locked = await ProductionVolumeFixture.CreateAsync(api);
        await ProductionVolumeFixture.SeedPeriodAsync(api, locked.ContractId, locked: true);
        using var client = ProductionVolumeFixture.Operator(api);

        using var draftResponse = await client.GetAsync(
            $"/api/v1/production-periods/context?contractId={draft.ContractId}&periodStart={ProductionVolumeFixture.PeriodStart}&periodEnd={ProductionVolumeFixture.PeriodEnd}");
        using var lockedResponse = await client.GetAsync(
            $"/api/v1/production-periods/context?contractId={locked.ContractId}&periodStart={ProductionVolumeFixture.PeriodStart}&periodEnd={ProductionVolumeFixture.PeriodEnd}");

        Assert.Equal(HttpStatusCode.BadRequest, draftResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, lockedResponse.StatusCode);
    }

    [Fact]
    public async Task Lists_recorded_volumes_of_a_period()
    {
        var f = await ProductionVolumeFixture.CreateAsync(api);
        using var client = ProductionVolumeFixture.Operator(api);
        using var created = await ProductionVolumeFixture.RecordAsync(client, ProductionVolumeFixture.ManualForm(f), Guid.NewGuid());

        var list = await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/production-volumes?contractId={f.ContractId}&periodStart={ProductionVolumeFixture.PeriodStart}&periodEnd={ProductionVolumeFixture.PeriodEnd}");

        Assert.Equal(1, list.GetArrayLength());
        Assert.Equal(f.ServiceCode, list[0].GetProperty("serviceCode").GetString());
    }
}
