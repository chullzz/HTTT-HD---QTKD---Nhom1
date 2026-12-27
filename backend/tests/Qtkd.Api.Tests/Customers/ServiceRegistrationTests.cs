using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Customers;

[Collection(ApiCollection.Name)]
public class ServiceRegistrationTests(ApiFactory api)
{
    private const string Endpoint = "/api/v1/service-registrations";
    private static int _taxCode = 751000000;

    private static Dictionary<string, string?> ValidInput() => new()
    {
        ["companyName"] = "Công ty TNHH Vận tải Biển Xanh",
        ["taxCode"] = $"0{Interlocked.Increment(ref _taxCode)}",
        ["address"] = "12 Nguyễn Tất Thành, Quận 4, TP.HCM",
        ["representative"] = "Trần Văn Nam",
        ["contactName"] = "Lê Thị Hoa",
        ["contactPhone"] = "0909123456",
        ["contactEmail"] = "hoa@bienxanh.vn",
        ["serviceNeeds"] = "Bốc xếp và lưu kho container 40 feet hằng tháng",
    };

    private async Task<JsonElement> Submit(Dictionary<string, string?> input)
    {
        var response = await Post(input, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<HttpResponseMessage> Post(Dictionary<string, string?> input, string? key)
    {
        using var anonymous = api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = JsonContent.Create(input) };
        if (key is not null)
            request.Headers.Add("Idempotency-Key", key);
        return await anonymous.SendAsync(request);
    }

    private async Task<List<Guid>> SavedIds(Dictionary<string, string?> input)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<CustomerRequest>()
            .Where(r => r.TaxCode == input["taxCode"]).Select(r => r.Id).ToListAsync();
    }

    [Fact]
    public async Task Same_key_and_content_returns_the_first_receipt_without_saving_or_notifying_again()
    {
        var input = ValidInput();
        var key = Guid.NewGuid().ToString();

        var first = await Post(input, key);
        var replay = await Post(input, key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var receipt = await first.Content.ReadFromJsonAsync<JsonElement>();
        var replayed = await replay.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(receipt.GetProperty("requestCode").GetString(), replayed.GetProperty("requestCode").GetString());
        var id = Assert.Single(await SavedIds(input));
        Assert.Equal(id, replayed.GetProperty("id").GetGuid());

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.Set<SystemAuditLog>().CountAsync(a => a.EntityId == id));
        Assert.Equal(1, await db.Set<Notification>().CountAsync(n => n.RelatedEntityId == id && n.RecipientUserId == IdentitySeed.Users.MinhAnh.Id));
    }

    [Fact]
    public async Task Different_keys_create_two_requests()
    {
        var input = ValidInput();
        await Submit(input);
        await Submit(input);
        Assert.Equal(2, (await SavedIds(input)).Count);
    }

    [Fact]
    public async Task Concurrent_submissions_with_the_same_key_create_one_request()
    {
        var input = ValidInput();
        var key = Guid.NewGuid().ToString();
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Post(input, key)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Single(await SavedIds(input));
    }

    [Fact]
    public async Task Same_key_with_other_content_is_refused()
    {
        var input = ValidInput();
        var key = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.Created, (await Post(input, key)).StatusCode);

        var response = await Post(new(input) { ["serviceNeeds"] = "Nhu cầu khác" }, key);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single(await SavedIds(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Missing_or_invalid_key_is_refused(string? key)
    {
        var input = ValidInput();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(input, key)).StatusCode);
        Assert.Empty(await SavedIds(input));
    }

    [Fact]
    public async Task Customer_without_account_submits_and_receives_request_code()
    {
        var input = ValidInput();
        var receipt = await Submit(input);

        Assert.Matches(@"^YC-[0-9]{4}-[0-9]{4}$", receipt.GetProperty("requestCode").GetString()!);
        Assert.Equal("Submitted", receipt.GetProperty("status").GetString());

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await db.Set<CustomerRequest>().SingleAsync(r => r.Id == receipt.GetProperty("id").GetGuid());
        Assert.Equal("ServiceRegistration", saved.RequestType);
        Assert.Equal(input["companyName"], saved.CompanyName);
        Assert.Equal(input["taxCode"], saved.TaxCode);
        Assert.Equal(input["address"], saved.Address);
        Assert.Equal(input["representative"], saved.Representative);
        Assert.Equal(input["contactName"], saved.ContactName);
        Assert.Equal(input["contactPhone"], saved.ContactPhone);
        Assert.Equal(input["contactEmail"], saved.ContactEmail);
        Assert.Equal(input["serviceNeeds"], saved.Content);
    }

    [Fact]
    public async Task Submitted_request_is_forwarded_to_active_sales_staff_and_audited()
    {
        var receipt = await Submit(ValidInput());
        var id = receipt.GetProperty("id").GetGuid();

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var salesUsers = await db.Set<User>()
            .Where(u => (u.Role.Code == "NV_KINH_DOANH" || u.Role.Code == "TP_KINH_DOANH") && u.Status == "Active")
            .Select(u => u.Id).ToListAsync();
        var recipients = await db.Set<Notification>().Where(n => n.RelatedEntityId == id)
            .Select(n => n.RecipientUserId!.Value).ToListAsync();
        Assert.NotEmpty(salesUsers);
        Assert.Equal(salesUsers.Order(), recipients.Order());
        Assert.Contains(IdentitySeed.Users.MinhAnh.Id, recipients);
        Assert.Contains(IdentitySeed.Users.ThuHa.Id, recipients);
        Assert.DoesNotContain(IdentitySeed.Users.QuocMinh.Id, recipients);

        var audit = await db.Set<SystemAuditLog>().SingleAsync(a => a.EntityId == id);
        Assert.Equal("SubmitServiceRegistration", audit.Action);
        Assert.Equal(receipt.GetProperty("requestCode").GetString(), audit.EntityCode);
        Assert.Equal("Submitted", audit.StatusAfter);
        Assert.Null(audit.UserId);
    }

    [Theory]
    [InlineData("companyName")]
    [InlineData("taxCode")]
    [InlineData("address")]
    [InlineData("representative")]
    [InlineData("contactName")]
    [InlineData("contactPhone")]
    [InlineData("contactEmail")]
    [InlineData("serviceNeeds")]
    public async Task Missing_required_information_is_reported_without_saving(string field)
    {
        var input = ValidInput();
        input[field] = "  ";
        await AssertRejected(input, field);
    }

    [Theory]
    [InlineData("taxCode", "12345")]
    [InlineData("taxCode", "0123456789-000")]
    [InlineData("contactPhone", "09ab123")]
    [InlineData("contactEmail", "not-an-email")]
    public async Task Invalid_format_is_reported_without_saving(string field, string value)
    {
        var input = ValidInput();
        input[field] = value;
        await AssertRejected(input, field);
    }

    [Theory]
    [InlineData("companyName", CustomerInputRules.CompanyNameMaxLength)]
    [InlineData("address", CustomerInputRules.AddressMaxLength)]
    [InlineData("representative", CustomerInputRules.RepresentativeMaxLength)]
    [InlineData("contactName", CustomerInputRules.ContactNameMaxLength)]
    [InlineData("contactPhone", CustomerInputRules.PhoneMaxLength)]
    [InlineData("contactEmail", CustomerInputRules.EmailMaxLength)]
    [InlineData("serviceNeeds", CustomerInputRules.ServiceNeedsMaxLength)]
    public async Task Too_long_field_is_reported_without_saving(string field, int maxLength)
    {
        var input = ValidInput();
        input[field] = OfLength(field, maxLength + 1);
        await AssertRejected(input, field);
    }

    [Fact]
    public async Task Fields_at_maximum_length_are_accepted()
    {
        var input = ValidInput();
        input["companyName"] = OfLength("companyName", CustomerInputRules.CompanyNameMaxLength);
        input["address"] = OfLength("address", CustomerInputRules.AddressMaxLength);
        input["representative"] = OfLength("representative", CustomerInputRules.RepresentativeMaxLength);
        input["contactName"] = OfLength("contactName", CustomerInputRules.ContactNameMaxLength);
        input["contactPhone"] = OfLength("contactPhone", CustomerInputRules.PhoneMaxLength);
        input["contactEmail"] = OfLength("contactEmail", CustomerInputRules.EmailMaxLength);
        input["serviceNeeds"] = OfLength("serviceNeeds", CustomerInputRules.ServiceNeedsMaxLength);

        var receipt = await Submit(input);

        using var scope = api.Services.CreateScope();
        var saved = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<CustomerRequest>()
            .SingleAsync(r => r.Id == receipt.GetProperty("id").GetGuid());
        Assert.Equal(input["companyName"], saved.CompanyName);
        Assert.Equal(input["contactPhone"], saved.ContactPhone);
        Assert.Equal(input["contactEmail"], saved.ContactEmail);
        Assert.Equal(input["serviceNeeds"], saved.Content);
    }

    /// <summary>Giá trị đúng định dạng của trường, dài đúng <paramref name="length"/> ký tự.</summary>
    private static string OfLength(string field, int length) => field switch
    {
        "contactPhone" => "0" + new string('9', length - 1),
        "contactEmail" => new string('a', length - "@bienxanh.vn".Length) + "@bienxanh.vn",
        _ => new string('A', length),
    };

    private async Task AssertRejected(Dictionary<string, string?> input, string field)
    {
        var response = await Post(input, Guid.NewGuid().ToString());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Set<CustomerRequest>().AnyAsync(r => r.CompanyName == input["companyName"] && r.ContactEmail == input["contactEmail"] && r.TaxCode == input["taxCode"]));
    }

    [Fact]
    public async Task Tax_code_and_phone_are_normalized_like_customer_creation()
    {
        var input = ValidInput();
        var digits = input["taxCode"]!;
        input["taxCode"] = $" {digits}001 ";
        input["contactPhone"] = "+84 909-123-456";
        var receipt = await Submit(input);

        using var scope = api.Services.CreateScope();
        var saved = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<CustomerRequest>()
            .SingleAsync(r => r.Id == receipt.GetProperty("id").GetGuid());
        Assert.Equal($"{digits}-001", saved.TaxCode);
        Assert.Equal("+84909123456", saved.ContactPhone);
    }

    [Fact]
    public async Task Concurrent_submissions_receive_distinct_request_codes()
    {
        var receipts = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Submit(ValidInput())));
        var codes = receipts.Select(r => r.GetProperty("requestCode").GetString()).ToList();
        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public async Task Sales_staff_list_and_open_requests_with_existing_customer_hint()
    {
        var input = ValidInput();
        var receipt = await Submit(input);
        var id = receipt.GetProperty("id").GetGuid();
        var code = receipt.GetProperty("requestCode").GetString();

        using var sales = api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        var list = await sales.GetFromJsonAsync<List<JsonElement>>($"{Endpoint}?status=Submitted&q={code}");
        Assert.Equal(id, Assert.Single(list!).GetProperty("id").GetGuid());

        var details = await sales.GetFromJsonAsync<JsonElement>($"{Endpoint}/{id}");
        Assert.Equal(input["serviceNeeds"], details.GetProperty("serviceNeeds").GetString());
        Assert.Equal(input["representative"], details.GetProperty("representative").GetString());
        Assert.Equal(JsonValueKind.Null, details.GetProperty("existingCustomer").ValueKind);

        var customer = new Dictionary<string, string?>
        {
            ["name"] = input["companyName"],
            ["taxCode"] = input["taxCode"],
            ["address"] = input["address"],
            ["representative"] = input["representative"],
            ["contactPerson"] = input["contactName"],
            ["phone"] = input["contactPhone"],
        };
        Assert.Equal(HttpStatusCode.Created, (await sales.PostAsJsonAsync("/api/v1/customers", customer)).StatusCode);
        var afterCustomer = await sales.GetFromJsonAsync<JsonElement>($"{Endpoint}/{id}");
        Assert.Equal(input["companyName"], afterCustomer.GetProperty("existingCustomer").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Only_sales_staff_can_read_requests()
    {
        var id = (await Submit(ValidInput())).GetProperty("id").GetGuid();

        using var anonymous = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Endpoint)).StatusCode);
        using var legal = api.CreateClientAs(IdentitySeed.Users.QuocMinh.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await legal.GetAsync($"{Endpoint}/{id}")).StatusCode);
        using var manager = api.CreateClientAs(IdentitySeed.Users.ThuHa.Id);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"{Endpoint}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"{Endpoint}/{Guid.NewGuid()}")).StatusCode);
    }
}
