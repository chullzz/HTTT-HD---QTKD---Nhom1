using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Pricing;

public partial class PriceListTests
{
    [Theory]
    [InlineData("0", "2027-01-01", "2027-01-31", "lines[0].unitPrice")]
    [InlineData("-1", "2027-01-01", "2027-01-31", "lines[0].unitPrice")]
    [InlineData("1.001", "2027-01-01", "2027-01-31", "lines[0].unitPrice")]
    [InlineData("10000000000000000", "2027-01-01", "2027-01-31", "lines[0].unitPrice")]
    [InlineData("100", "2027-02-01", "2027-01-31", "startDate")]
    [InlineData("100", "", "2027-01-31", "startDate")]
    [InlineData("100", "2027-01-01", "", "endDate")]
    public async Task Invalid_fields_keep_database_unchanged(string price, string start, string end, string field)
    {
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var response = await Create(client, customer, services, price: price, start: start, end: end);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty(field, out _));
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Set<PriceList>().AnyAsync(p => p.CustomerId == customer));
    }

    [Theory]
    [InlineData("scope")]
    [InlineData("empty")]
    [InlineData("duplicate")]
    [InlineData("inactive")]
    [InlineData("unknown")]
    [InlineData("suspended")]
    public async Task Missing_scope_or_invalid_catalog_lines_are_rejected(string scenario)
    {
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        if (scenario is "inactive" or "suspended")
        {
            using var scope = api.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (scenario == "inactive") await db.Set<Service>().Where(s => s.Id == services[0]).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Inactive"));
            else await db.Set<Customer>().Where(s => s.Id == customer).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, CustomerStatus.Suspended));
        }
        var lines = scenario switch { "empty" => Array.Empty<Guid>(), "duplicate" => new[] { services[0], services[0] }, "unknown" => new[] { Guid.NewGuid() }, _ => services };
        using var response = await Create(client, scenario == "scope" ? Guid.Empty : customer, lines);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("Approved", "2027-01-15", "2027-02-15", true)]
    [InlineData("Active", "2026-12-01", "2027-01-01", true)]
    [InlineData("Approved", "2027-01-31", "2027-02-01", true)]
    [InlineData("Active", "2026-12-01", "2027-02-28", true)]
    [InlineData("Active", "2027-02-01", "2027-02-28", false)]
    [InlineData("Draft", "2027-01-01", "2027-01-31", false)]
    public async Task Overlap_uses_customer_service_approved_status_and_closed_date_boundaries(string status, string start, string end, bool overlaps)
    {
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var first = await Create(client, customer, [services[0]]);
        var id = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == id).ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, status));
        using var response = await Create(client, customer, [services[0]], start: start, end: end);
        Assert.Equal(overlaps ? HttpStatusCode.Conflict : HttpStatusCode.Created, response.StatusCode);
        if (overlaps)
            Assert.Equal(id, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("conflicts")[0].GetProperty("id").GetGuid());
        using var otherService = await Create(client, customer, [services[1]], start: start, end: end);
        Assert.Equal(HttpStatusCode.Created, otherService.StatusCode);
    }

    [Fact]
    public async Task Concurrent_create_and_submit_replay_one_document_and_one_director_round_visible_in_inbox()
    {
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var key = Guid.NewGuid();
        var creates = await Task.WhenAll(Create(client, customer, services, key), Create(client, customer, services, key));
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Created }, creates.Select(r => r.StatusCode).Order().ToArray());
        var documents = await Task.WhenAll(creates.Select(r => r.Content.ReadFromJsonAsync<JsonElement>()));
        var id = documents[0].GetProperty("id").GetGuid();
        Assert.Equal(id, documents[1].GetProperty("id").GetGuid());
        var submits = await Task.WhenAll(client.PostAsync($"/api/v1/pricelists/{id}/submit", null), client.PostAsync($"/api/v1/pricelists/{id}/submit", null));
        Assert.All(submits, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var submitted = await submits[0].Content.ReadFromJsonAsync<PriceListDetail>();
        Assert.Equal("PendingApproval", submitted!.Status);
        Assert.Equal(submitted.ApprovalInstanceId, (await submits[1].Content.ReadFromJsonAsync<PriceListDetail>())!.ApprovalInstanceId);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var pending = await director.GetFromJsonAsync<List<PendingApprovalItem>>("/api/v1/approvals/pending");
        var item = Assert.Single(pending!, p => p.DocumentId == id);
        Assert.Equal("Bảng giá", item.DocumentTypeName);
        Assert.Equal(1, item.StepOrderNo);
        Assert.Equal("Ban Giám đốc", item.StepName);
        var content = await director.GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/{item.InstanceId}");
        Assert.Single(content!.CurrentRound.Steps);
        Assert.Contains(content.Fields, f => f.Value == "01/01/2027 – 31/01/2027");
        Assert.Contains(content.Fields, f => f.Value.Contains("100,00 ₫ / Container"));
        Assert.Contains(content.Fields, f => f.Value.Contains("Container") && f.Value.Contains("Điều kiện áp dụng dòng giá"));
        // Quyết định của Ban Giám đốc (TASK-34) được kiểm thử ở PriceListApprovalTests.
        Assert.True(content.IsActionable);
        using var legal = api.CreateClientAs(IdentitySeed.Users.QuocMinh.Id);
        Assert.DoesNotContain((await legal.GetFromJsonAsync<List<PendingApprovalItem>>("/api/v1/approvals/pending"))!, p => p.DocumentId == id);
        Assert.Equal(HttpStatusCode.Forbidden, (await legal.GetAsync($"/api/v1/approvals/{item.InstanceId}")).StatusCode);
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.Set<ApprovalInstance>().CountAsync(i => i.DocumentType == "PriceList" && i.DocumentId == id));
            Assert.Equal(1, await db.Set<SystemAuditLog>().CountAsync(a => a.EntityId == id && a.Action == "CreatePriceList"));
            Assert.Equal(1, await db.Set<SystemAuditLog>().CountAsync(a => a.EntityId == id && a.Action == "SubmitPriceList"));
            await db.Set<Customer>().Where(c => c.Id == customer).ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, CustomerStatus.Suspended));
        }
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/pricelists/{id}/submit", null)).StatusCode);
        foreach (var response in creates.Concat(submits)) response.Dispose();
    }

    [Fact]
    public async Task Lookup_and_document_permissions_keep_catalog_management_private_and_only_owner_can_submit()
    {
        var (customer, services) = await Fixture();
        using var owner = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var other = api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        using var legal = api.CreateClientAs(IdentitySeed.Users.QuocMinh.Id);
        using var anonymous = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/pricelists")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/pricelists/lookups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync("/api/v1/services", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await legal.GetAsync("/api/v1/pricelists/lookups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Create(legal, customer, services)).StatusCode);
        using var created = await Create(owner, customer, services);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/pricelists/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/v1/pricelists/{id}/submit", null)).StatusCode);
        Assert.DoesNotContain((await other.GetFromJsonAsync<List<PriceListDetail>>("/api/v1/pricelists"))!, p => p.Id == id);
    }

    [Fact]
    public async Task Service_group_scope_is_visible_to_owner_and_director()
    {
        var (customer, services) = await Fixture();
        using var owner = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var created = await Create(owner, customer, services, groupId: CatalogSeed.Groups[0].Id);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var detail = await created.Content.ReadFromJsonAsync<PriceListDetail>();
        Assert.Equal(CatalogSeed.Groups[0].Name, detail!.ServiceGroupName);
        using var submitted = await owner.PostAsync($"/api/v1/pricelists/{detail.Id}/submit", null);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        var pending = await submitted.Content.ReadFromJsonAsync<PriceListDetail>();
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var document = await director.GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/{pending!.ApprovalInstanceId}");
        Assert.Contains(document!.Fields, field => field.Label == "Nhóm dịch vụ" && field.Value == CatalogSeed.Groups[0].Name);
    }

    [Fact]
    public async Task Legacy_timestamp_and_open_end_still_overlap_on_the_same_business_day()
    {
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var created = await Create(client, customer, services);
        var id = (await created.Content.ReadFromJsonAsync<PriceListDetail>())!.Id;
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == id)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active")
                    .SetProperty(x => x.EffectiveFrom, new DateTimeOffset(2027, 1, 1, 14, 0, 0, TimeSpan.Zero))
                    .SetProperty(x => x.EffectiveTo, (DateTimeOffset?)null));
        using var response = await Create(client, customer, services, start: "2027-01-01", end: "2027-01-01");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Concurrent_catalog_change_and_create_keep_unit_snapshot_consistent()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);
        var service = await admin.GetFromJsonAsync<ServiceDetails>($"/api/v1/services/{services[0]}");
        var newUnit = await admin.PostAsJsonAsync("/api/v1/units-of-measure", new UnitInput("New-" + Guid.NewGuid().ToString("N")[..8], null));
        var unit = await newUnit.Content.ReadFromJsonAsync<UnitDetails>();
        var update = new ServiceInput(service!.Code, service.Name, service.ServiceGroupId, unit!.Id, service.TaxRateId, false, null);
        var responses = await Task.WhenAll(Create(sales, customer, [services[0]]), admin.PutAsJsonAsync($"/api/v1/services/{services[0]}", update));
        Assert.Equal(HttpStatusCode.Created, responses[0].StatusCode);
        Assert.Contains(responses[1].StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });
        var saved = await responses[0].Content.ReadFromJsonAsync<PriceListDetail>();
        var current = await admin.GetFromJsonAsync<ServiceDetails>($"/api/v1/services/{services[0]}");
        Assert.Equal(current!.Unit, Assert.Single(saved!.Lines).Unit);
        foreach (var response in responses) response.Dispose();
    }

    [Fact]
    public async Task Invalid_saved_draft_lists_scope_and_date_errors_without_creating_round()
    {
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var created = await Create(client, customer, services);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Set<PriceList>().Where(p => p.Id == id).ExecuteUpdateAsync(p => p.SetProperty(x => x.CustomerId, (Guid?)null).SetProperty(x => x.EffectiveTo, (DateTimeOffset?)null));
        using var response = await client.PostAsync($"/api/v1/pricelists/{id}/submit", null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.True(errors.TryGetProperty("customerId", out _));
        Assert.True(errors.TryGetProperty("endDate", out _));
        Assert.False(await db.Set<ApprovalInstance>().AnyAsync(i => i.DocumentId == id));
        Assert.Equal("Draft", (await client.GetFromJsonAsync<PriceListDetail>($"/api/v1/pricelists/{id}"))!.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_workflow_or_empty_approver_snapshot_does_not_submit(bool emptyApprovers)
    {
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var created = await Create(client, customer, services);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        try
        {
            if (emptyApprovers)
                await db.Set<WorkflowStep>().Where(s => s.Id == ApprovalSeed.PriceListDirectorStepId).ExecuteUpdateAsync(s => s.SetProperty(x => x.ApproverRoleCode, (string?)null).SetProperty(x => x.ApproverUserId, IdentitySeed.Users.MinhAnh.Id));
            else await db.Set<WorkflowDefinition>().Where(w => w.Id == ApprovalSeed.PriceListDefinitionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, WorkflowDefinitionStatus.Inactive));
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/v1/pricelists/{id}/submit", null)).StatusCode);
            Assert.False(await db.Set<ApprovalInstance>().AnyAsync(i => i.DocumentId == id));
            Assert.Equal("Draft", (await client.GetFromJsonAsync<PriceListDetail>($"/api/v1/pricelists/{id}"))!.Status);
        }
        finally
        {
            await db.Set<WorkflowDefinition>().Where(w => w.Id == ApprovalSeed.PriceListDefinitionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, WorkflowDefinitionStatus.Active));
            await db.Set<WorkflowStep>().Where(s => s.Id == ApprovalSeed.PriceListDirectorStepId).ExecuteUpdateAsync(s => s.SetProperty(x => x.ApproverRoleCode, IdentitySeed.Roles.GiamDoc.Code).SetProperty(x => x.ApproverUserId, (Guid?)null));
        }
    }

    [Theory]
    [InlineData("CreatePriceList")]
    [InlineData("SubmitPriceList")]
    public async Task Audit_failure_rolls_back_document_lines_or_submission_and_retry_succeeds(string action)
    {
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        Guid? id = null;
        if (action == "SubmitPriceList")
        {
            using var created = await Create(client, customer, services);
            id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // The trigger is fault injection at the persistence boundary, not a replacement for API assertions.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION task31_reject_audit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN IF NEW.entity_type = 'PriceList' THEN RAISE EXCEPTION 'task31 audit unavailable'; END IF; RETURN NEW; END; $$;
            CREATE TRIGGER task31_reject_audit BEFORE INSERT ON system_audit_logs FOR EACH ROW EXECUTE FUNCTION task31_reject_audit();
            """);
        var key = Guid.NewGuid();
        try
        {
            using var failed = id.HasValue ? await client.PostAsync($"/api/v1/pricelists/{id}/submit", null) : await Create(client, customer, services, key);
            Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
            if (id.HasValue)
            {
                Assert.Equal("Draft", (await client.GetFromJsonAsync<PriceListDetail>($"/api/v1/pricelists/{id}"))!.Status);
                Assert.False(await db.Set<ApprovalInstance>().AnyAsync(i => i.DocumentId == id));
            }
            else Assert.False(await db.Set<PriceList>().AnyAsync(p => p.CustomerId == customer));
        }
        finally { await db.Database.ExecuteSqlRawAsync("DROP TRIGGER task31_reject_audit ON system_audit_logs; DROP FUNCTION task31_reject_audit();"); }
        using var retry = id.HasValue ? await client.PostAsync($"/api/v1/pricelists/{id}/submit", null) : await Create(client, customer, services, key);
        Assert.Equal(id.HasValue ? HttpStatusCode.OK : HttpStatusCode.Created, retry.StatusCode);
    }
}
