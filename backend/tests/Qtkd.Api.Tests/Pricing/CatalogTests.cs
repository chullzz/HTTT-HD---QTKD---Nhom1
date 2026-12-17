using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Pricing;

[Collection(ApiCollection.Name)]
public class CatalogTests(ApiFactory api)
{
    private HttpClient Admin() => api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..Math.Min(prefix.Length + 15, 30)];
    private static async Task<Guid> Created(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<(Guid Id, ServiceInput Input)> Service()
    {
        using var client = Admin();
        var unit = await Created(await client.PostAsJsonAsync("/api/v1/units-of-measure", new UnitInput(Unique("Unit"), "Original unit")));
        var tax = await Created(await client.PostAsJsonAsync("/api/v1/tax-rates", new TaxInput(Unique("Tax"), 0.08m, "Original tax")));
        var input = new ServiceInput(Unique("SVC"), Unique("Service"), CatalogSeed.Groups[0].Id, unit, tax, true, "Original service");
        return (await Created(await client.PostAsJsonAsync("/api/v1/services", input)), input);
    }

    [Fact]
    public async Task Create_update_read_and_filter_services_and_write_before_after_audits()
    {
        using var client = Admin();
        var (id, input) = await Service();
        var changed = input with { Name = "Bốc xếp thử nghiệm", Description = "Updated", IsMandatoryOnPayment = false };
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/services/{id}", changed)).StatusCode);
        var fetched = await client.GetFromJsonAsync<ServiceDetails>($"/api/v1/services/{id}");
        Assert.Equal(changed.Name, fetched!.Name);
        Assert.Equal(changed.Description, fetched.Description);
        Assert.Equal(input.Code.ToUpperInvariant(), fetched.Code);
        Assert.Equal(input.UnitOfMeasureId, fetched.UnitOfMeasureId);
        Assert.Equal(0.08m, fetched.DefaultTaxRate);
        Assert.False(fetched.IsMandatoryOnPayment);
        Assert.Equal("Active", fetched.Status);
        Assert.False(fetched.IsInUse);
        var filtered = await client.GetFromJsonAsync<List<ServiceDetails>>($"/api/v1/services?q={Uri.EscapeDataString(input.Code)}&group={input.ServiceGroupId}&status=Active");
        Assert.Equal(id, Assert.Single(filtered!).Id);
        Assert.Empty((await client.GetFromJsonAsync<List<ServiceDetails>>($"/api/v1/services?q={input.Code}&status=Inactive"))!);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/services?status=Unknown")).StatusCode);
        using var scope = api.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>().Where(a => a.EntityId == id).ToListAsync();
        Assert.Equal(2, logs.Count);
        var audit = Assert.Single(logs, a => a.Action == "UpdateService");
        Assert.Equal(IdentitySeed.Users.QuanTriVien.Id, audit.UserId);
        var changes = JsonDocument.Parse(audit.ChangesJson!).RootElement;
        Assert.Equal(input.Name, changes.GetProperty("before").GetProperty("Name").GetString());
        Assert.Equal(changed.Name, changes.GetProperty("after").GetProperty("Name").GetString());
    }

    [Fact]
    public async Task Unused_unit_and_tax_can_be_edited_but_tax_remains_locked_after_service_deletion()
    {
        using var client = Admin();
        var unitName = Unique("Unit");
        var unitId = await Created(await client.PostAsJsonAsync("/api/v1/units-of-measure", new UnitInput(unitName, null)));
        var taxName = Unique("Tax");
        var taxId = await Created(await client.PostAsJsonAsync("/api/v1/tax-rates", new TaxInput(taxName, 0m, null)));
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/units-of-measure/{unitId}", new UnitInput(unitName + "x", "Updated unit"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/tax-rates/{taxId}", new TaxInput(taxName, 0.1m, "Updated tax"))).StatusCode);
        var input = new ServiceInput(Unique("SVC"), "Service", CatalogSeed.Groups[1].Id, unitId, taxId, false, null);
        var id = await Created(await client.PostAsJsonAsync("/api/v1/services", input));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/v1/tax-rates/{taxId}", new TaxInput(taxName, 0.08m, null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/tax-rates/{taxId}", new TaxInput(taxName + "x", 0.1m, "Allowed metadata"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/services/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/services/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/v1/tax-rates/{taxId}", new TaxInput(taxName, 0.05m, null))).StatusCode);
        var tax = (await client.GetFromJsonAsync<List<TaxRate>>("/api/v1/tax-rates"))!.Single(t => t.Id == taxId);
        Assert.Equal(0.1m, tax.Rate);
        Assert.True(tax.HasBeenUsed);
        var unit = (await client.GetFromJsonAsync<List<UnitDetails>>("/api/v1/units-of-measure"))!.Single(u => u.Id == unitId);
        Assert.Equal(unitName + "x", unit.Name);
        Assert.Equal("Updated unit", unit.Description);
    }

    [Theory]
    [InlineData("Contract")]
    [InlineData("PriceList")]
    [InlineData("Production")]
    [InlineData("Payment")]
    public async Task Each_usage_blocks_deletion_and_deactivation_preserves_existing_documents(string usage)
    {
        using var client = Admin();
        var (id, input) = await Service();
        await AddUsage(id, usage);
        var detail = await client.GetFromJsonAsync<ServiceDetails>($"/api/v1/services/{id}");
        Assert.True(detail!.IsInUse);
        Assert.Equal(usage != "Contract", detail.IsIdentityLocked);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/v1/services/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/services/{id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/v1/services/{id}/deactivate", null)).StatusCode);
        var active = await client.GetFromJsonAsync<List<ServiceDetails>>($"/api/v1/services?status=Active&q={input.Code}");
        Assert.Empty(active!);
        Assert.Equal("Inactive", (await client.GetFromJsonAsync<ServiceDetails>($"/api/v1/services/{id}"))!.Status);
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Set<Service>().AnyAsync(s => s.Id == id));
        if (usage == "Contract") Assert.True(await db.Set<ContractService>().AnyAsync(s => s.ServiceId == id));
        if (usage == "PriceList") Assert.Equal("Snapshot unit", (await db.Set<PriceListLine>().SingleAsync(s => s.ServiceId == id)).Unit);
        if (usage == "Production") Assert.Equal(3m, (await db.Set<ProductionVolume>().SingleAsync(s => s.ServiceId == id)).Quantity);
        if (usage == "Payment")
        {
            // Đổi thuế mặc định trên Dịch vụ không được sửa thuế đã lưu trên Bảng thanh toán.
            var tax = await Created(await client.PostAsJsonAsync("/api/v1/tax-rates", new TaxInput(Unique("Tax"), 0.1m, null)));
            Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/services/{id}", input with { TaxRateId = tax })).StatusCode);
            var line = await db.Set<PaymentSheetLine>().SingleAsync(s => s.ServiceId == id);
            Assert.Equal(0.08m, line.TaxRate);
            Assert.Equal("Snapshot unit", line.Unit);
        }
    }

    [Theory]
    [InlineData("PriceList")]
    [InlineData("Production")]
    [InlineData("Payment")]
    public async Task Operational_usage_locks_service_identity_and_shared_unit_name_but_allows_metadata(string usage)
    {
        using var client = Admin();
        var (id, input) = await Service();
        await AddUsage(id, usage);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/v1/services/{id}", input with { Code = Unique("Changed") })).StatusCode);
        var otherUnit = await Created(await client.PostAsJsonAsync("/api/v1/units-of-measure", new UnitInput(Unique("Other"), null)));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/v1/services/{id}", input with { UnitOfMeasureId = otherUnit })).StatusCode);
        var unit = (await client.GetFromJsonAsync<List<UnitDetails>>("/api/v1/units-of-measure"))!.Single(u => u.Id == input.UnitOfMeasureId);
        Assert.True(unit.IsNameLocked);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/v1/units-of-measure/{unit.Id}", new UnitInput(Unique("Changed"), null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/units-of-measure/{unit.Id}", new UnitInput(unit.Name, "Description changed"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/services/{id}", input with { Name = "New service name", Description = "Allowed" })).StatusCode);
    }

    [Fact]
    public async Task Unused_service_identity_can_change_and_selection_does_not_lock_unit_name()
    {
        using var client = Admin();
        var (id, input) = await Service();
        var name = Unique("Changed");
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/units-of-measure/{input.UnitOfMeasureId}", new UnitInput(name, null))).StatusCode);
        var unit = await Created(await client.PostAsJsonAsync("/api/v1/units-of-measure", new UnitInput(Unique("Other"), null)));
        var changed = input with { Code = Unique("New"), UnitOfMeasureId = unit };
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/services/{id}", changed)).StatusCode);
        var row = await client.GetFromJsonAsync<ServiceDetails>($"/api/v1/services/{id}");
        Assert.Equal(changed.Code.ToUpperInvariant(), row!.Code);
        Assert.Equal(unit, row.UnitOfMeasureId);
    }

    [Theory]
    [InlineData("services")]
    [InlineData("units-of-measure")]
    [InlineData("tax-rates")]
    [InlineData("service-groups")]
    public async Task Management_requires_admin_for_every_catalog(string endpoint)
    {
        using var anonymous = api.CreateClient();
        using var staff = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var admin = Admin();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/v1/{endpoint}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync($"/api/v1/{endpoint}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/{endpoint}")).StatusCode);
        if (endpoint == "service-groups") return;
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsJsonAsync($"/api/v1/{endpoint}", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PutAsJsonAsync($"/api/v1/{endpoint}/{Guid.NewGuid()}", new { })).StatusCode);
        if (endpoint == "services")
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.DeleteAsync($"/api/v1/services/{Guid.NewGuid()}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync($"/api/v1/services/{Guid.NewGuid()}/deactivate", null)).StatusCode);
        }
    }

    [Theory]
    [InlineData("units-of-measure", "{\"name\":\"  \"}")]
    [InlineData("tax-rates", "{\"name\":\"Tax\",\"rate\":-0.01}")]
    [InlineData("tax-rates", "{\"name\":\"Tax\",\"rate\":1.01}")]
    [InlineData("tax-rates", "{\"name\":\"Tax\",\"rate\":0.12345}")]
    [InlineData("tax-rates", "{\"name\":\"Tax\"}")]
    [InlineData("services", "{\"code\":\"!\",\"name\":\"\"}")]
    public async Task Invalid_fields_do_not_create_catalog_entries(string endpoint, string json)
    {
        using var client = Admin();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/v1/{endpoint}", new StringContent(json, global::System.Text.Encoding.UTF8, "application/json"))).StatusCode);
    }

    [Fact]
    public async Task Unknown_references_and_duplicate_codes_are_rejected_and_concurrent_creation_has_one_winner()
    {
        using var client = Admin();
        var (_, input) = await Service();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/services", input with { Code = Unique("Unknown"), TaxRateId = Guid.NewGuid() })).StatusCode);
        var duplicate = await client.PostAsJsonAsync("/api/v1/services", input with { Code = input.Code.ToLowerInvariant() });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var fresh = input with { Code = Unique("Concurrent") };
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => client.PostAsJsonAsync("/api/v1/services", fresh)));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Audit_failure_rolls_back_service_and_tax_usage_mark_and_clean_retry_succeeds()
    {
        using var client = Admin();
        var (_, input) = await Service();
        var unusedTax = await Created(await client.PostAsJsonAsync("/api/v1/tax-rates", new TaxInput(Unique("Unused"), 0.05m, null)));
        var fresh = input with { Code = Unique("Rollback"), TaxRateId = unusedTax };
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION task30_reject_audit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'task30 audit unavailable'; END; $$;
            CREATE TRIGGER task30_reject_audit BEFORE INSERT ON system_audit_logs
            FOR EACH ROW EXECUTE FUNCTION task30_reject_audit();
            """);
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError, (await client.PostAsJsonAsync("/api/v1/services", fresh)).StatusCode);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER task30_reject_audit ON system_audit_logs; DROP FUNCTION task30_reject_audit();");
        }
        Assert.False(await db.Set<Service>().AnyAsync(s => s.Code == fresh.Code.ToUpperInvariant()));
        Assert.False((await db.Set<TaxRate>().SingleAsync(t => t.Id == unusedTax)).HasBeenUsed);
        await Created(await client.PostAsJsonAsync("/api/v1/services", fresh));
    }

    private async Task AddUsage(Guid serviceId, string usage)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = new Customer { Id = Guid.NewGuid(), Code = Unique("KH")[..12], Name = "Customer", TaxCode = Unique("T")[..10], Address = "Port", Representative = "An", ContactPerson = "Binh", Phone = "0901234567" };
        var contract = new Contract { Id = Guid.NewGuid(), Code = Unique("HD"), CustomerId = customer.Id, Name = "Contract", DocumentTypeId = DocumentTypeSeed.Contract.Id, CreatedBy = IdentitySeed.Users.MinhAnh.Id, Status = ContractStatus.Active };
        db.AddRange(customer, contract);
        if (usage == "Contract") db.Add(new ContractService { Id = Guid.NewGuid(), ContractId = contract.Id, ServiceId = serviceId });
        else
        {
            var priceList = new PriceList { Id = Guid.NewGuid(), Code = Unique("BG"), ContractId = contract.Id, CustomerId = customer.Id, DocumentTypeId = DocumentTypeSeed.Contract.Id, EffectiveFrom = DateTimeOffset.UtcNow, CreatedBy = IdentitySeed.Users.MinhAnh.Id };
            var period = new ProductionPeriod { Id = Guid.NewGuid(), ContractId = contract.Id, PeriodName = "Period", PeriodStart = DateTimeOffset.UtcNow, PeriodEnd = DateTimeOffset.UtcNow.AddDays(30) };
            db.AddRange(priceList, period);
            if (usage == "PriceList") db.Add(new PriceListLine { Id = Guid.NewGuid(), PriceListId = priceList.Id, ServiceId = serviceId, Unit = "Snapshot unit", UnitPrice = 100 });
            if (usage == "Production") db.Add(new ProductionVolume { Id = Guid.NewGuid(), PeriodId = period.Id, ServiceId = serviceId, OccurrenceDate = DateTimeOffset.UtcNow, Quantity = 3, Unit = "Snapshot unit", CreatedBy = IdentitySeed.Users.MinhAnh.Id });
            if (usage == "Payment")
            {
                var sheet = new PaymentSheet { Id = Guid.NewGuid(), Code = Unique("BT"), ContractId = contract.Id, CustomerId = customer.Id, PeriodId = period.Id, DocumentTypeId = DocumentTypeSeed.PaymentSheet.Id, CreatedBy = IdentitySeed.Users.MinhAnh.Id };
                db.Add(sheet);
                db.Add(new PaymentSheetLine { Id = Guid.NewGuid(), PaymentSheetId = sheet.Id, ServiceId = serviceId, PriceListId = priceList.Id, Unit = "Snapshot unit", TaxRate = 0.08m, Quantity = 1, UnitPrice = 100, LineTotal = 100, TaxAmount = 8 });
            }
        }
        await db.SaveChangesAsync();
    }
}
