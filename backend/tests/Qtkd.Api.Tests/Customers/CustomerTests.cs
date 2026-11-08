using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Shared;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;

namespace Qtkd.Api.Tests.Customers;

[Collection(ApiCollection.Name)]
public class CustomerTests(ApiFactory api)
{
    private const string Endpoint = "/api/v1/customers";
    private static int _taxCode = 740000000;

    [Fact]
    public async Task Created_customer_can_be_read_with_its_original_creator()
    {
        using var creator = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var input = ValidInput();

        var response = await creator.PostAsJsonAsync(Endpoint, input);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetGuid();
        Assert.NotEqual(Guid.Empty, id);
        Assert.Matches(@"^KH-[0-9]{4}-[0-9]{4}$", created.GetProperty("code").GetString()!);
        Assert.Equal("Active", created.GetProperty("status").GetString());
        Assert.NotNull(response.Headers.Location);
        Assert.Equal(new Uri(creator.BaseAddress!, $"{Endpoint}/{id}"),
            new Uri(creator.BaseAddress!, response.Headers.Location));

        using var reader = api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        var fetched = await reader.GetFromJsonAsync<JsonElement>($"{Endpoint}/{id}");
        foreach (var field in input)
        {
            Assert.Equal(field.Value, fetched.GetProperty(field.Key).GetString());
        }

        Assert.Equal(created.GetProperty("code").GetString(), fetched.GetProperty("code").GetString());
        Assert.Equal(IdentitySeed.Users.MinhAnh.Id, fetched.GetProperty("createdBy").GetProperty("id").GetGuid());
        Assert.Equal("Nguyễn Minh Anh", fetched.GetProperty("createdBy").GetProperty("fullName").GetString());
        Assert.Equal("Kinh doanh", fetched.GetProperty("createdBy").GetProperty("departmentName").GetString());
        Assert.Equal(created.GetProperty("createdAt").GetDateTimeOffset(), fetched.GetProperty("createdAt").GetDateTimeOffset());
    }

    [Theory]
    [InlineData("name")]
    [InlineData("taxCode")]
    [InlineData("address")]
    [InlineData("representative")]
    [InlineData("contactPerson")]
    [InlineData("phone")]
    public async Task Missing_required_information_is_reported_without_saving(string field)
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var input = ValidInput();
        var validValue = input[field];
        input[field] = "   ";

        var response = await client.PostAsJsonAsync(Endpoint, input);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("customer.validation_failed", error.GetProperty("code").GetString());
        Assert.NotEmpty(error.GetProperty("errors").GetProperty(field).EnumerateArray());
        input[field] = validValue;
        var retry = await client.PostAsJsonAsync(Endpoint, input);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
    }

    [Theory]
    [InlineData(" 0314582796001 ", "0314582796-001", " +84 28-3822 1234 ", "+842838221234")]
    [InlineData(" 0314582796-002 ", "0314582796-002", " 028-3822 1234 ", "02838221234")]
    [InlineData(" 0314582796 ", "0314582796", " 0903 456-789 ", "0903456789")]
    public async Task Saved_customer_preserves_normalized_tax_phone_and_optional_fields(
        string taxCode, string expectedTaxCode, string phone, string expectedPhone)
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var input = ValidInput();
        input["taxCode"] = taxCode;
        input["phone"] = phone;
        input["name"] = "  Công ty Chi nhánh  ";
        input["position"] = "  ";
        input["email"] = null;

        var response = await client.PostAsJsonAsync(Endpoint, input);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var saved = await client.GetFromJsonAsync<JsonElement>(response.Headers.Location);
        Assert.Equal(expectedTaxCode, saved.GetProperty("taxCode").GetString());
        Assert.Equal(expectedPhone, saved.GetProperty("phone").GetString());
        Assert.Equal("Công ty Chi nhánh", saved.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("position").ValueKind);
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("email").ValueKind);
    }

    [Theory]
    [InlineData("taxCode", "031458279")]
    [InlineData("taxCode", "0314582796000")]
    [InlineData("taxCode", "0314582796-000")]
    [InlineData("taxCode", "031458 2796")]
    [InlineData("taxCode", "031458279A")]
    [InlineData("taxCode", "031458279-6001")]
    [InlineData("taxCode", "+0314582796")]
    [InlineData("phone", "0903call789")]
    [InlineData("phone", "090+3456789")]
    [InlineData("phone", "+ - ")]
    [InlineData("email", "invalid-email")]
    public async Task Invalid_formats_are_reported_without_saving(string field, string value)
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var input = ValidInput();
        var validValue = input[field];
        input[field] = value;

        var response = await client.PostAsJsonAsync(Endpoint, input);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("customer.validation_failed", error.GetProperty("code").GetString());
        Assert.NotEmpty(error.GetProperty("errors").GetProperty(field).EnumerateArray());
        input[field] = validValue;
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(Endpoint, input)).StatusCode);
    }

    [Fact]
    public async Task Retrying_a_saved_tax_code_returns_the_original_customer_without_overwriting_it()
    {
        using var creator = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var input = ValidInput();
        input["taxCode"] += "001";
        var first = await creator.PostAsJsonAsync(Endpoint, input);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var original = await first.Content.ReadFromJsonAsync<JsonElement>();
        input["taxCode"] = input["taxCode"]!.Insert(10, "-");
        input["name"] = "Thông tin nhập lại không ghi đè";
        using var colleague = api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);

        var retry = await colleague.PostAsJsonAsync(Endpoint, input);

        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);
        var error = await retry.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("customer.tax_code_exists", error.GetProperty("code").GetString());
        Assert.Equal("Khách hàng đã tồn tại", error.GetProperty("title").GetString());
        var existing = error.GetProperty("existingCustomer");
        foreach (var field in new[] { "id", "code", "name", "status" })
            Assert.Equal(original.GetProperty(field).GetString(), existing.GetProperty(field).GetString());
        var reopened = await colleague.GetFromJsonAsync<JsonElement>($"{Endpoint}/{existing.GetProperty("id").GetGuid()}");
        Assert.Equal(original.ToString(), reopened.ToString());
    }

    [Fact]
    public async Task Only_sales_staff_and_sales_manager_can_create_and_read_shared_customers()
    {
        using var staff = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var created = await staff.PostAsJsonAsync(Endpoint, ValidInput());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var anonymous = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(Endpoint, ValidInput())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(created.Headers.Location)).StatusCode);

        foreach (var user in new[] { IdentitySeed.Users.QuocMinh, IdentitySeed.Users.DucHung, IdentitySeed.Users.QuanTriVien })
        {
            using var outsider = api.CreateClientAs(user.Id);
            Assert.Equal(HttpStatusCode.Forbidden, (await outsider.PostAsJsonAsync(Endpoint, ValidInput())).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await outsider.GetAsync(created.Headers.Location)).StatusCode);
        }

        using var manager = api.CreateClientAs(IdentitySeed.Users.ThuHa.Id);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync(created.Headers.Location)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await manager.PostAsJsonAsync(Endpoint, ValidInput())).StatusCode);
    }

    [Fact]
    public async Task Concurrent_submissions_create_one_customer_and_return_the_same_existing_profile()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var input = ValidInput();
        input["taxCode"] += "999";

        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(i =>
        {
            var payload = new Dictionary<string, string?>(input);
            if (i % 2 == 0)
                payload["taxCode"] = payload["taxCode"]!.Insert(10, "-");
            return client.PostAsJsonAsync(Endpoint, payload);
        }));

        var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        var created = await winner.Content.ReadFromJsonAsync<JsonElement>();
        foreach (var response in responses.Where(r => r != winner))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var conflict = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(created.GetProperty("id").GetGuid(), conflict.GetProperty("existingCustomer").GetProperty("id").GetGuid());
        }
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(winner.Headers.Location)).StatusCode);
    }

    [Fact]
    public async Task Audit_storage_failure_rolls_back_customer_and_allows_a_clean_retry()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var input = ValidInput();
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Fault injection at the real storage boundary; all outcome assertions remain HTTP.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION task06_reject_audit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'task06 audit storage unavailable'; END; $$;
            CREATE TRIGGER task06_reject_audit BEFORE INSERT ON customer_audit_logs
                FOR EACH ROW EXECUTE FUNCTION task06_reject_audit();
            """);
        try
        {
            var response = await client.PostAsJsonAsync(Endpoint, input);
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("customer.save_failed", error.GetProperty("code").GetString());
            Assert.DoesNotContain("task06 audit storage", error.ToString());
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER task06_reject_audit ON customer_audit_logs;
                DROP FUNCTION task06_reject_audit();
                """);
        }

        var retry = await client.PostAsJsonAsync(Endpoint, input);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        var saved = await client.GetFromJsonAsync<JsonElement>(retry.Headers.Location);
        Assert.Equal(input["taxCode"], saved.GetProperty("taxCode").GetString());
        Assert.Equal(IdentitySeed.Users.MinhAnh.Id, saved.GetProperty("createdBy").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Unknown_customer_returns_a_structured_not_found_error()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        var response = await client.GetAsync($"{Endpoint}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("customer.not_found", error.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Concurrent_distinct_tax_codes_receive_distinct_customer_codes()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        var responses = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(_ => client.PostAsJsonAsync(Endpoint, ValidInput())));

        var codes = new HashSet<string>();
        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var saved = await client.GetFromJsonAsync<JsonElement>(response.Headers.Location);
            Assert.True(codes.Add(saved.GetProperty("code").GetString()!));
        }
    }

    [Fact]
    public async Task Duplicate_suspended_customer_is_opened_without_reactivation()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var input = ValidInput();
        var created = await client.PostAsJsonAsync(Endpoint, input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var original = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = original.GetProperty("id").GetGuid();
        // Setup only: changing status is deliberately outside TASK-06's HTTP interface.
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<Customer>().Where(c => c.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, CustomerStatus.Suspended));
        }

        var retry = await client.PostAsJsonAsync(Endpoint, input);

        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);
        var conflict = await retry.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(id, conflict.GetProperty("existingCustomer").GetProperty("id").GetGuid());
        Assert.Equal("Suspended", conflict.GetProperty("existingCustomer").GetProperty("status").GetString());
        var reopened = await client.GetFromJsonAsync<JsonElement>(created.Headers.Location);
        Assert.Equal("Suspended", reopened.GetProperty("status").GetString());
        Assert.Equal(original.GetProperty("createdAt").GetString(), reopened.GetProperty("createdAt").GetString());
    }

    private static Dictionary<string, string?> ValidInput() => new()
    {
        ["name"] = "Công ty Logistics Demo",
        ["taxCode"] = Interlocked.Increment(ref _taxCode).ToString("D10"),
        ["address"] = "25 Nguyễn Thị Minh Khai, TP. Hồ Chí Minh",
        ["representative"] = "Trần Minh Hải",
        ["position"] = "Giám đốc",
        ["contactPerson"] = "Nguyễn Thị Lan",
        ["phone"] = "0903456789",
        ["email"] = "lan@example.com"
    };
}
