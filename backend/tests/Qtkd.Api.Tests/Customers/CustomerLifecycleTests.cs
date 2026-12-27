using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Pricing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;
using Qtkd.Api.Tests.Contracts;

namespace Qtkd.Api.Tests.Customers;

[Collection(ApiCollection.Name)]
public class CustomerLifecycleTests(ApiFactory api)
{
    private const string Endpoint = "/api/v1/customers";
    private static int _taxCode = 760000000;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sales_can_edit_all_information_except_identity_and_audit_only_changed_fields(bool suspended)
    {
        using var creator = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var original = await Create(creator);
        var id = original.GetProperty("id").GetGuid();
        if (suspended) await Change(creator, original, "suspend");
        var current = await creator.GetFromJsonAsync<JsonElement>($"{Endpoint}/{id}");
        var input = UpdateInput(current);
        input["name"] = "  Công ty mới  ";
        input["taxCode"] = Interlocked.Increment(ref _taxCode).ToString("D10") + "001";
        input["address"] = "  Cảng mới  ";
        input["representative"] = "  Trần Minh Hải  ";
        input["position"] = "  ";
        input["contactPerson"] = "  Nguyễn Thị Lan  ";
        input["phone"] = " +84 28-3822 1234 ";
        input["email"] = "  new@example.com  ";
        input["code"] = "KH-FAKE";
        input["status"] = "Active";
        input["createdBy"] = Guid.NewGuid();
        input["createdAt"] = DateTimeOffset.UtcNow;
        using var manager = api.CreateClientAs(IdentitySeed.Users.ThuHa.Id);

        var response = await manager.PutAsJsonAsync($"{Endpoint}/{id}", input);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Công ty mới", saved.GetProperty("name").GetString());
        Assert.Equal(((string)input["taxCode"]!).Insert(10, "-"), saved.GetProperty("taxCode").GetString());
        Assert.Equal("Cảng mới", saved.GetProperty("address").GetString());
        Assert.Equal("Trần Minh Hải", saved.GetProperty("representative").GetString());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("position").ValueKind);
        Assert.Equal("Nguyễn Thị Lan", saved.GetProperty("contactPerson").GetString());
        Assert.Equal("+842838221234", saved.GetProperty("phone").GetString());
        Assert.Equal("new@example.com", saved.GetProperty("email").GetString());
        foreach (var key in new[] { "id", "code", "createdAt", "status", "createdBy" })
            Assert.Equal(current.GetProperty(key).ToString(), saved.GetProperty(key).ToString());
        Assert.Equal(current.GetProperty("version").GetInt32() + 1, saved.GetProperty("version").GetInt32());
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var audit = await db.Set<SystemAuditLog>().SingleAsync(a => a.EntityId == id && a.Action == "UpdateCustomer");
        Assert.Equal(IdentitySeed.Users.ThuHa.Id, audit.UserId);
        Assert.Equal("Customer", audit.EntityType);
        Assert.Equal(saved.GetProperty("code").GetString(), audit.EntityCode);
        using var changes = JsonDocument.Parse(audit.ChangesJson!);
        var before = changes.RootElement.GetProperty("before");
        var after = changes.RootElement.GetProperty("after");
        Assert.Equal(8, before.EnumerateObject().Count());
        foreach (var field in before.EnumerateObject())
        {
            Assert.Equal(original.GetProperty(field.Name).ToString(), field.Value.ToString());
            Assert.Equal(saved.GetProperty(field.Name).ToString(), after.GetProperty(field.Name).ToString());
        }
        Assert.Single(await db.Set<AuditLog>().Where(a => a.CustomerId == id).ToListAsync());
        Assert.NotNull((await db.Set<Customer>().SingleAsync(c => c.Id == id)).UpdatedAt);
    }

    [Fact]
    public async Task Normalized_no_op_keeps_version_timestamp_and_audit_unchanged()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var original = await Create(client);
        var input = UpdateInput(original);
        input["name"] = "  " + original.GetProperty("name").GetString() + "  ";
        input["phone"] = "0903 456-789";
        var response = await client.PutAsJsonAsync(Url(original), input);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(original.ToString(), (await response.Content.ReadFromJsonAsync<JsonElement>()).ToString());
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = original.GetProperty("id").GetGuid();
        Assert.False(await db.Set<SystemAuditLog>().AnyAsync(a => a.EntityId == id && a.Action == "UpdateCustomer"));
        Assert.Single(await db.Set<SystemAuditLog>().Where(a => a.EntityId == id).ToListAsync());
        Assert.Null((await db.Set<Customer>().SingleAsync(c => c.Id == id)).UpdatedAt);
    }

    [Theory]
    [InlineData("name", " ")]
    [InlineData("taxCode", " ")]
    [InlineData("address", " ")]
    [InlineData("representative", " ")]
    [InlineData("contactPerson", " ")]
    [InlineData("phone", " ")]
    [InlineData("taxCode", "0314582796000")]
    [InlineData("taxCode", "031458 2796")]
    [InlineData("taxCode", "031458279A")]
    [InlineData("taxCode", "031458279-6001")]
    [InlineData("phone", "090+123")]
    [InlineData("phone", "abc")]
    [InlineData("email", "invalid-email")]
    public async Task Update_reuses_create_validation_and_preserves_saved_data(string field, string value)
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var original = await Create(client);
        var input = UpdateInput(original);
        input[field] = value;
        var response = await client.PutAsJsonAsync(Url(original), input);
        await Error(response, HttpStatusCode.BadRequest, "customer.validation_failed", field);
        Assert.Equal(original.ToString(), (await client.GetFromJsonAsync<JsonElement>(Url(original))).ToString());
    }

    [Fact]
    public async Task Duplicate_tax_code_is_checked_after_normalization_excluding_self()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var first = await Create(client, branch: true);
        var second = await Create(client);
        var input = UpdateInput(second);
        input["taxCode"] = first.GetProperty("taxCode").GetString()!.Replace("-", "");
        var response = await client.PutAsJsonAsync(Url(second), input);
        await Error(response, HttpStatusCode.Conflict, "customer.tax_code_exists");
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(first.GetProperty("id").GetGuid(), error.GetProperty("existingCustomer").GetProperty("id").GetGuid());
        input = UpdateInput(first);
        input["name"] = "Được sửa với MST của chính mình";
        input["taxCode"] = first.GetProperty("taxCode").GetString()!.Replace("-", "");
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(Url(first), input)).StatusCode);
    }

    [Fact]
    public async Task Concurrent_edits_allow_one_winner_and_write_one_audit()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var original = await Create(client);
        var one = UpdateInput(original);
        one["name"] = "Người sửa thứ nhất";
        var two = UpdateInput(original);
        two["address"] = "Địa chỉ sửa thứ hai";
        var responses = await Task.WhenAll(client.PutAsJsonAsync(Url(original), one), client.PutAsJsonAsync(Url(original), two));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        await Error(Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "customer.version_conflict");
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = original.GetProperty("id").GetGuid();
        Assert.Equal(2, await db.Set<SystemAuditLog>().Where(a => a.EntityId == id).CountAsync());
        var latest = await client.GetFromJsonAsync<JsonElement>(Url(original));
        Assert.Equal(2, latest.GetProperty("version").GetInt32());
        // Một cập nhật chỉ đổi tên không đưa các trường không đổi vào nhật ký.
        var audit = await db.Set<SystemAuditLog>().SingleAsync(a => a.EntityId == id && a.Action == "UpdateCustomer");
        using var changes = JsonDocument.Parse(audit.ChangesJson!);
        Assert.Single(changes.RootElement.GetProperty("before").EnumerateObject());
    }

    [Fact]
    public async Task Concurrent_updates_to_the_same_tax_code_keep_the_database_unique()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var first = await Create(client);
        var second = await Create(client);
        var one = UpdateInput(first);
        var two = UpdateInput(second);
        var taxCode = Interlocked.Increment(ref _taxCode).ToString("D10");
        one["taxCode"] = taxCode;
        two["taxCode"] = taxCode;
        var responses = await Task.WhenAll(client.PutAsJsonAsync(Url(first), one), client.PutAsJsonAsync(Url(second), two));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        await Error(Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "customer.tax_code_exists");
    }

    [Theory]
    [InlineData("suspend")]
    [InlineData("reactivate")]
    public async Task Status_change_requires_reason_and_a_valid_version(string action)
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var original = await Create(client);
        if (action == "reactivate") original = await Change(client, original, "suspend");
        foreach (var reason in new string?[] { null, "", "   " })
            await Error(await client.PostAsJsonAsync($"{Url(original)}/{action}", new { reason, version = original.GetProperty("version").GetInt32() }),
                HttpStatusCode.BadRequest, "customer.validation_failed", "reason");
        await Error(await client.PostAsJsonAsync($"{Url(original)}/{action}", new { reason = "Lý do" }),
            HttpStatusCode.BadRequest, "customer.validation_failed", "version");
        Assert.Equal(original.ToString(), (await client.GetFromJsonAsync<JsonElement>(Url(original))).ToString());
    }

    [Fact]
    public async Task Suspend_and_reactivate_preserve_identity_contracts_and_previous_suspension_reason()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var original = await Create(client);
        var id = original.GetProperty("id").GetGuid();
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contracts = new[] { ContractStatus.Draft, ContractStatus.PendingApproval, ContractStatus.Approved, ContractStatus.Active }
            .Select(status => new Contract
            {
                Id = Guid.NewGuid(),
                CustomerId = id,
                Code = "HD-" + Guid.NewGuid().ToString("N")[..12],
                Name = "Hợp đồng " + status,
                DocumentTypeId = DocumentTypeSeed.Contract.Id,
                Status = status,
                CreatedBy = IdentitySeed.Users.VanBinh.Id
            }).ToArray();
        db.AddRange(contracts);
        await db.SaveChangesAsync();

        var suspended = await Change(client, original, "suspend", "  Nợ chưa đối soát  ");
        Assert.Equal("Suspended", suspended.GetProperty("status").GetString());
        Assert.Equal("Nợ chưa đối soát", suspended.GetProperty("suspensionReason").GetString());
        Assert.Equal(4, suspended.GetProperty("contracts").GetArrayLength());
        foreach (var contract in contracts)
        {
            var metadata = Assert.Single(suspended.GetProperty("contracts").EnumerateArray(), c => c.GetProperty("id").GetGuid() == contract.Id);
            Assert.Equal(contract.Status.ToString(), metadata.GetProperty("status").GetString());
        }
        await Error(await client.PostAsJsonAsync($"{Url(suspended)}/suspend", new { reason = "Lặp", version = 2 }), HttpStatusCode.Conflict, "customer.status_changed");
        await Error(await client.PostAsJsonAsync($"{Url(suspended)}/reactivate", new { reason = "Cũ", version = 1 }), HttpStatusCode.Conflict, "customer.version_conflict");
        var active = await Change(client, suspended, "reactivate", "Đã đối soát");
        Assert.Equal("Active", active.GetProperty("status").GetString());
        Assert.Equal("Nợ chưa đối soát", active.GetProperty("suspensionReason").GetString());
        foreach (var key in new[] { "id", "code", "taxCode", "createdAt", "createdBy" })
            Assert.Equal(original.GetProperty(key).ToString(), active.GetProperty(key).ToString());
        Assert.Equal(3, active.GetProperty("version").GetInt32());
        await Error(await client.PostAsJsonAsync($"{Url(active)}/reactivate", new { reason = "Lặp", version = 3 }), HttpStatusCode.Conflict, "customer.status_changed");
        var audits = await db.Set<SystemAuditLog>().Where(a => a.EntityId == id && a.Action != "CreateCustomer").OrderBy(a => a.CreatedAt).ToListAsync();
        Assert.Equal(2, audits.Count);
        Assert.Equal(("SuspendCustomer", "Active", "Suspended", "Nợ chưa đối soát"), (audits[0].Action, audits[0].StatusBefore, audits[0].StatusAfter, audits[0].Note));
        Assert.Equal(("ReactivateCustomer", "Suspended", "Active", "Đã đối soát"), (audits[1].Action, audits[1].StatusBefore, audits[1].StatusAfter, audits[1].Note));
        Assert.All(audits, a => Assert.Equal(IdentitySeed.Users.MinhAnh.Id, a.UserId));
        db.ChangeTracker.Clear();
        foreach (var contract in contracts)
            Assert.Equal(contract.Status, (await db.Set<Contract>().SingleAsync(c => c.Id == contract.Id)).Status);
    }

    [Fact]
    public async Task Concurrent_suspensions_have_one_winner_and_one_audit()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var original = await Create(client);
        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => client.PostAsJsonAsync($"{Url(original)}/suspend", new { reason = "Tạm ngưng", version = 1 })));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        var failed = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var error = await failed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(error.GetProperty("code").GetString(), new[] { "customer.status_changed", "customer.version_conflict" });
        using var scope = api.Services.CreateScope();
        var id = original.GetProperty("id").GetGuid();
        Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>().Where(a => a.EntityId == id).CountAsync());
    }

    [Theory]
    [InlineData("update")]
    [InlineData("suspend")]
    [InlineData("reactivate")]
    public async Task Audit_failure_rolls_back_customer_and_allows_retry(string action)
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var original = await Create(client);
        if (action == "reactivate") original = await Change(client, original, "suspend");
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = original.GetProperty("id").GetGuid();
        var initialCount = await db.Set<SystemAuditLog>().CountAsync(a => a.EntityId == id);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION task37_reject_audit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'task37 audit storage failure'; END; $$;
            CREATE TRIGGER task37_reject_audit BEFORE INSERT ON system_audit_logs
            FOR EACH ROW EXECUTE FUNCTION task37_reject_audit();
            """);
        try
        {
            var response = await Send();
            await Error(response, HttpStatusCode.InternalServerError, "customer.save_failed");
            Assert.DoesNotContain("task37 audit storage", await response.Content.ReadAsStringAsync());
            Assert.Equal(original.ToString(), (await client.GetFromJsonAsync<JsonElement>(Url(original))).ToString());
            Assert.Equal(initialCount, await db.Set<SystemAuditLog>().CountAsync(a => a.EntityId == id));
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER task37_reject_audit ON system_audit_logs; DROP FUNCTION task37_reject_audit();");
        }
        Assert.Equal(HttpStatusCode.OK, (await Send()).StatusCode);

        Task<HttpResponseMessage> Send()
        {
            if (action != "update") return client.PostAsJsonAsync($"{Url(original)}/{action}", new { reason = "Lý do", version = original.GetProperty("version").GetInt32() });
            var input = UpdateInput(original);
            input["name"] = "Cập nhật nguyên tử";
            return client.PutAsJsonAsync(Url(original), input);
        }
    }

    [Fact]
    public async Task Mutations_enforce_authorization_and_report_missing_customers_and_versions()
    {
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var original = await Create(sales);
        foreach (var userId in new Guid?[] { null, IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.QuanTriVien.Id })
        {
            using var client = userId is null ? api.CreateClient() : api.CreateClientAs(userId.Value);
            var status = userId is null ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden;
            Assert.Equal(status, (await client.PutAsJsonAsync(Url(original), UpdateInput(original))).StatusCode);
            foreach (var action in new[] { "suspend", "reactivate" })
                Assert.Equal(status, (await client.PostAsJsonAsync($"{Url(original)}/{action}", new { reason = "Lý do", version = 1 })).StatusCode);
        }
        await Error(await sales.PutAsJsonAsync($"{Endpoint}/{Guid.NewGuid()}", UpdateInput(original)), HttpStatusCode.NotFound, "customer.not_found");
        foreach (var action in new[] { "suspend", "reactivate" })
            await Error(await sales.PostAsJsonAsync($"{Endpoint}/{Guid.NewGuid()}/{action}", new { reason = "Lý do", version = 1 }), HttpStatusCode.NotFound, "customer.not_found");
        var input = UpdateInput(original);
        input.Remove("version");
        await Error(await sales.PutAsJsonAsync(Url(original), input), HttpStatusCode.BadRequest, "customer.validation_failed", "version");
    }

    [Fact]
    public async Task Suspension_blocks_contract_creation_and_reactivation_restores_customer_selection()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var original = await Create(client);
        var id = original.GetProperty("id").GetGuid();
        var suspended = await Change(client, original, "suspend");
        var activeCustomers = await client.GetFromJsonAsync<JsonElement>($"{Endpoint}?status=Active");
        Assert.DoesNotContain(activeCustomers.EnumerateArray(), c => c.GetProperty("id").GetGuid() == id);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(id.ToString()), "customerId");
        form.Add(new StringContent("Hợp đồng bị chặn"), "name");
        form.Add(new StringContent("2026-11-01"), "startDate");
        form.Add(new StringContent("2027-11-01"), "endDate");
        form.Add(new StringContent("1000"), "value");
        form.Add(new StringContent("VND"), "currency");
        form.Add(new StringContent("Thanh toán"), "paymentTerms");
        form.Add(new StringContent("Vận chuyển"), "serviceTerms");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostContractAsync(form)).StatusCode);
        await Change(client, suspended, "reactivate");
        activeCustomers = await client.GetFromJsonAsync<JsonElement>($"{Endpoint}?status=Active");
        Assert.Single(activeCustomers.EnumerateArray(), c => c.GetProperty("id").GetGuid() == id);
        Assert.Equal(HttpStatusCode.Created, (await client.PostContractAsync(form)).StatusCode);
    }

    private static string Url(JsonElement customer) => $"{Endpoint}/{customer.GetProperty("id").GetGuid()}";
    private static Dictionary<string, object?> UpdateInput(JsonElement customer)
    {
        var input = new Dictionary<string, object?>();
        foreach (var key in new[] { "name", "taxCode", "address", "representative", "position", "contactPerson", "phone", "email" })
            input[key] = customer.GetProperty(key).GetString();
        input["version"] = customer.GetProperty("version").GetInt32();
        return input;
    }

    private static async Task<JsonElement> Create(HttpClient client, bool branch = false)
    {
        var response = await client.PostAsJsonAsync(Endpoint, new
        {
            name = "Khách hàng Task-37",
            taxCode = Interlocked.Increment(ref _taxCode).ToString("D10") + (branch ? "001" : ""),
            address = "Cảng Cát Lái",
            representative = "Trần Hải",
            position = "Giám đốc",
            contactPerson = "Nguyễn Lan",
            phone = "0903456789",
            email = "lan@example.com"
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> Change(HttpClient client, JsonElement customer, string action, string reason = "Lý do nghiệp vụ")
    {
        var response = await client.PostAsJsonAsync($"{Url(customer)}/{action}", new { reason, version = customer.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task Error(HttpResponseMessage response, HttpStatusCode status, string code, string? field = null)
    {
        Assert.Equal(status, response.StatusCode);
        var error = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, error.GetProperty("code").GetString());
        if (field is not null) Assert.NotEmpty(error.GetProperty("errors").GetProperty(field).EnumerateArray());
    }
}
