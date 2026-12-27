using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;

namespace Qtkd.Api.Tests.Billing;

/// <summary>TASK-94 (PB-46, UC-44): danh sách, tổng hợp và chi tiết Công nợ.</summary>
[Collection(ApiCollection.Name)]
public sealed class ReceivableQueriesTests(RealContractApiFactory api)
{
    private static readonly Guid Accountant = IdentitySeed.Users.ThuHuong.Id;
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);

    [Fact]
    public async Task List_shows_customer_sheet_amounts_due_date_and_status()
    {
        var (sheet, receivable) = await SeedAsync(1_000m, 400m, Today.AddDays(5));
        var customer = await api.QueryAsync(db => db.Set<Customer>().AsNoTracking().SingleAsync(c => c.Id == sheet.CustomerId));

        var item = Assert.Single(Items(await ListAsync($"customerId={sheet.CustomerId}")));

        Assert.Equal(
            (receivable.Id, customer.Id, customer.Code, customer.Name, sheet.Id, sheet.Code),
            (item.GetProperty("id").GetGuid(), item.GetProperty("customerId").GetGuid(), Text(item, "customerCode"), Text(item, "customerName"),
                item.GetProperty("paymentSheetId").GetGuid(), Text(item, "paymentSheetCode")));
        Assert.Equal((1_000m, 400m, 600m), Amounts(item));
        Assert.Equal((Iso(Today.AddDays(5)), "PartiallyPaid"), (Text(item, "dueDate"), Text(item, "status")));
    }

    [Fact]
    public async Task Status_is_recomputed_and_every_receivable_matches_exactly_one_status_filter()
    {
        var (first, outstanding) = await SeedAsync(100m, 0m, Today);
        var (_, partial) = await SeedAsync(100m, 10m, Today.AddDays(1), first, storedStatus: "Overdue");
        var (_, settled) = await SeedAsync(100m, 100m, Today.AddDays(-30), first, storedStatus: "Overdue");
        var (_, overdue) = await SeedAsync(100m, 0m, Today.AddDays(-1), first);
        var (_, overduePartial) = await SeedAsync(100m, 60m, Today.AddDays(-9), first, storedStatus: "PartiallyPaid");
        var expected = new Dictionary<string, Guid[]>
        {
            ["Outstanding"] = [outstanding.Id],
            ["PartiallyPaid"] = [partial.Id],
            ["Settled"] = [settled.Id],
            ["Overdue"] = [overduePartial.Id, overdue.Id],
        };

        foreach (var (status, ids) in expected)
        {
            var items = Items(await ListAsync($"customerId={first.CustomerId}&status={status}"));
            Assert.Equal(ids, items.Select(Id));
            Assert.All(items, i => Assert.Equal(status, Text(i, "status")));
        }

        // Khoản còn nợ xếp trước theo hạn, khoản Đã thanh toán xếp cuối dù hạn sớm nhất.
        Assert.Equal(
            [overduePartial.Id, overdue.Id, outstanding.Id, partial.Id, settled.Id],
            Items(await ListAsync($"customerId={first.CustomerId}")).Select(Id));
    }

    [Theory]
    [InlineData("2026-06-15T16:59:59Z", "Outstanding")] // 23:59 ngày hạn, giờ Việt Nam
    [InlineData("2026-06-15T17:00:00Z", "Overdue")] // 00:00 ngày hôm sau, ngày UTC vẫn là ngày hạn
    [InlineData("2026-06-15T23:59:59Z", "Overdue")]
    public async Task Overdue_follows_the_vietnam_calendar_day(string now, string expected)
    {
        var (sheet, receivable) = await SeedAsync(100m, 0m, new DateOnly(2026, 6, 15));
        await using var scope = api.Services.CreateAsyncScope();
        var queries = ActivatorUtilities.CreateInstance<ReceivableQueries>(
            scope.ServiceProvider, new FixedClock(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture)));

        var list = await queries.ListAsync(new ReceivableFilter(sheet.CustomerId, expected, null, null), CancellationToken.None);
        var detail = await queries.DetailAsync(receivable.Id, CancellationToken.None);

        Assert.Equal(expected, Assert.Single(list.Items).Status);
        Assert.Equal(expected == "Overdue" ? 100m : 0m, list.Totals.OverdueAmount);
        Assert.Equal(expected, detail!.Status);
    }

    [Fact]
    public async Task Due_date_range_includes_both_ends_and_combines_with_other_filters()
    {
        var from = Today.AddDays(10);
        var (first, onStart) = await SeedAsync(100m, 0m, from);
        await SeedAsync(100m, 0m, from.AddDays(-1), first);
        var (_, onEnd) = await SeedAsync(100m, 50m, from.AddDays(5), first);
        var (_, after) = await SeedAsync(100m, 0m, from.AddDays(6), first);
        var (other, _) = await SeedAsync(100m, 0m, from);
        var customer = $"customerId={first.CustomerId}";

        async Task AssertIdsAsync(string query, params Guid[] ids) =>
            Assert.Equal(ids, Items(await ListAsync(query)).Select(Id));

        await AssertIdsAsync($"{customer}&dueFrom={Iso(from)}&dueTo={Iso(from.AddDays(5))}", onStart.Id, onEnd.Id);
        await AssertIdsAsync($"{customer}&dueFrom={Iso(from)}", onStart.Id, onEnd.Id, after.Id);
        await AssertIdsAsync($"{customer}&dueFrom={Iso(from)}&dueTo={Iso(from)}", onStart.Id);
        await AssertIdsAsync($"{customer}&dueFrom={Iso(from)}&dueTo=9999-12-31&status=PartiallyPaid", onEnd.Id);

        var customers = Items(await ListAsync($"dueFrom={Iso(from)}&dueTo={Iso(from)}")).Select(i => i.GetProperty("customerId").GetGuid()).ToList();
        Assert.Contains(first.CustomerId, customers);
        Assert.Contains(other.CustomerId, customers);
    }

    [Fact]
    public async Task Customer_summary_and_totals_follow_the_filter()
    {
        var (first, _) = await SeedAsync(1_000m, 250m, Today.AddDays(-3));
        await SeedAsync(500m, 0m, Today.AddDays(20), first);
        await SeedAsync(300m, 300m, Today.AddDays(-40), first);

        var all = await ListAsync($"customerId={first.CustomerId}");
        var summary = Assert.Single(all.GetProperty("customers").EnumerateArray());
        Assert.Equal(first.CustomerId, summary.GetProperty("customerId").GetGuid());
        foreach (var figures in new[] { summary, all.GetProperty("totals") })
        {
            Assert.Equal((1_800m, 550m, 1_250m), Amounts(figures));
            Assert.Equal(750m, figures.GetProperty("overdueAmount").GetDecimal());
        }

        // Hạn gần nhất chỉ xét khoản còn nợ, bỏ qua khoản đã trả đủ có hạn sớm hơn.
        Assert.Equal(Iso(Today.AddDays(-3)), Text(summary, "nearestDueDate"));

        var settled = await ListAsync($"customerId={first.CustomerId}&status=Settled");
        Assert.Equal((300m, 300m, 0m), Amounts(settled.GetProperty("totals")));
        Assert.Equal(JsonValueKind.Null, Assert.Single(settled.GetProperty("customers").EnumerateArray()).GetProperty("nearestDueDate").ValueKind);
    }

    [Fact]
    public async Task Unfiltered_list_adds_up_across_customers()
    {
        var (first, _) = await SeedAsync(700m, 0m, Today.AddDays(-2));
        var (second, _) = await SeedAsync(900m, 100m, Today.AddDays(2));

        var body = await ListAsync("");

        var items = Items(body);
        var customers = body.GetProperty("customers").EnumerateArray().ToList();
        Assert.Equal(items.Select(i => i.GetProperty("customerId").GetGuid()).Distinct().Count(), customers.Count);
        foreach (var customerId in new[] { first.CustomerId, second.CustomerId })
        {
            Assert.Single(customers, c => c.GetProperty("customerId").GetGuid() == customerId);
        }

        foreach (var name in new[] { "totalAmount", "paidAmount", "remainingAmount" })
        {
            var total = body.GetProperty("totals").GetProperty(name).GetDecimal();
            Assert.Equal(total, items.Sum(i => i.GetProperty(name).GetDecimal()));
            Assert.Equal(total, customers.Sum(c => c.GetProperty(name).GetDecimal()));
        }
    }

    [Fact]
    public async Task Customer_options_ignore_the_filter_and_skip_customers_without_receivables()
    {
        var (withReceivable, _) = await SeedAsync(100m, 0m, Today);
        var withoutReceivable = await PaymentSheetScenario.SeedSheetAsync(api, "Approved");

        var body = await ListAsync($"customerId={withoutReceivable.CustomerId}");

        Assert.Empty(Items(body));
        Assert.Empty(body.GetProperty("customers").EnumerateArray());
        Assert.Equal((0m, 0m, 0m), Amounts(body.GetProperty("totals")));
        var options = body.GetProperty("customerOptions").EnumerateArray().Select(Id).ToList();
        Assert.Single(options, id => id == withReceivable.CustomerId);
        Assert.DoesNotContain(withoutReceivable.CustomerId, options);
    }

    [Theory]
    [InlineData("dueFrom=2026-07-02&dueTo=2026-07-01", "dueFrom")]
    [InlineData("dueFrom=01/07/2026", "dueFrom")]
    [InlineData("dueTo=2026-02-30", "dueTo")]
    [InlineData("status=Paid", "status")]
    [InlineData("status=1", "status")]
    [InlineData("customerId=abc", "customerId")]
    public async Task Invalid_filter_is_rejected_on_the_field(string query, string field)
    {
        using var client = api.CreateClientAs(Accountant);

        using var response = await client.GetAsync($"/api/v1/receivables?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal(field, Assert.Single(errors.EnumerateObject()).Name);
    }

    [Fact]
    public async Task Detail_shows_sheet_contract_and_payment_history_newest_first()
    {
        var recordedBy = IdentitySeed.Users.BaoNgoc;
        // Hai phần tử đầu thiếu trường như dữ liệu mẫu, phần tử cuối đủ trường như UC-45 và ghi sau trong cùng ngày.
        var records = $$"""
            [
              {"paidAt":"2026-06-01T09:30:00+00:00","amount":300,"method":"BankTransfer","note":"UNC-01"},
              {"paidAt":"2026-06-10T00:00:00Z","amount":50,"method":"Cash"},
              {"id":"{{Guid.NewGuid()}}","paidAt":"2026-06-10T00:00:00Z","amount":200,"method":"Cash","documentNumber":"PT-02","note":null,
               "attachments":[{"id":"{{Guid.NewGuid()}}","fileName":"phieu-thu.pdf","contentType":"application/pdf","sizeBytes":10,"checksumSha256":"x","storagePath":"secret/path","uploadedById":"{{recordedBy.Id}}","uploadedAt":"2026-06-10T02:00:00Z","visibility":"Internal"}],
               "recordedBy":"{{recordedBy.Id}}","recordedAt":"2026-06-10T02:00:00Z","idempotencyKey":"{{Guid.NewGuid()}}","requestHash":"secret-hash"}
            ]
            """;
        var (sheet, receivable) = await SeedAsync(1_000m, 500m, new DateOnly(2026, 6, 15), paymentRecords: records);
        var (customer, contract, period) = await api.QueryAsync(async db => (
            await db.Set<Customer>().AsNoTracking().SingleAsync(c => c.Id == sheet.CustomerId),
            await db.Set<Contract>().AsNoTracking().SingleAsync(c => c.Id == sheet.ContractId),
            await db.Set<ProductionPeriod>().AsNoTracking().SingleAsync(p => p.Id == sheet.PeriodId)));

        using var client = api.CreateClientAs(Accountant);
        var json = await client.GetStringAsync($"/api/v1/receivables/{receivable.Id}");
        var body = JsonSerializer.Deserialize<JsonElement>(json);

        Assert.Equal((1_000m, 500m, 500m), Amounts(body));
        Assert.Equal(("2026-06-15", "Overdue"), (Text(body, "dueDate"), Text(body, "status")));
        Assert.Equal((customer.Code, customer.Name), (Text(body, "customerCode"), Text(body, "customerName")));
        Assert.Equal((sheet.Id, sheet.Code, period.PeriodName), (body.GetProperty("paymentSheetId").GetGuid(), Text(body, "paymentSheetCode"), Text(body, "periodName")));
        Assert.Equal((contract.Code, contract.Name), (Text(body, "contractCode"), Text(body, "contractName")));

        var payments = body.GetProperty("payments").EnumerateArray().ToList();
        Assert.Equal(
            [("2026-06-10", 200m), ("2026-06-10", 50m), ("2026-06-01", 300m)],
            payments.Select(p => (Text(p, "paidOn"), p.GetProperty("amount").GetDecimal())));
        Assert.Equal((200m, "Cash", "PT-02", recordedBy.FullName),
            (payments[0].GetProperty("amount").GetDecimal(), Text(payments[0], "method"), Text(payments[0], "documentNumber"), Text(payments[0], "recordedByName")));
        Assert.Equal("phieu-thu.pdf", Assert.Single(payments[0].GetProperty("attachments").EnumerateArray()).GetProperty("fileName").GetString());
        Assert.Equal((300m, "BankTransfer", null, null, "UNC-01"),
            (payments[2].GetProperty("amount").GetDecimal(), Text(payments[2], "method"), Text(payments[2], "documentNumber"), Text(payments[2], "recordedByName"), Text(payments[2], "note")));
        Assert.DoesNotContain("secret", json);
    }

    [Fact]
    public async Task Detail_without_payments_has_an_empty_history_and_unknown_id_is_not_found()
    {
        var (_, receivable) = await SeedAsync(1_000m, 0m, Today);
        using var client = api.CreateClientAs(Accountant);

        var body = await client.GetFromJsonAsync<JsonElement>($"/api/v1/receivables/{receivable.Id}");
        Assert.Empty(body.GetProperty("payments").EnumerateArray());

        using var missing = await client.GetAsync($"/api/v1/receivables/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Only_users_with_settlement_view_can_read()
    {
        var (_, receivable) = await SeedAsync(1_000m, 0m, Today);
        string[] paths = ["/api/v1/receivables", $"/api/v1/receivables/{receivable.Id}"];

        foreach (var (user, expected) in new[]
        {
            (IdentitySeed.Users.ThuHuong, HttpStatusCode.OK),
            (IdentitySeed.Users.BaoNgoc, HttpStatusCode.OK),
            (IdentitySeed.Users.DucHung, HttpStatusCode.OK),
            (IdentitySeed.Users.MinhHoang, HttpStatusCode.Forbidden),
        })
        {
            using var client = api.CreateClientAs(user.Id);
            foreach (var path in paths)
            {
                using var response = await client.GetAsync(path);
                Assert.True(expected == response.StatusCode, $"{user.Username} {path}: {response.StatusCode}");
            }
        }
    }

    /// <param name="sameCustomerAs">Bảng thanh toán đã có, để khoản mới thuộc cùng Khách hàng.</param>
    private async Task<(PaymentSheet Sheet, Receivable Receivable)> SeedAsync(
        decimal total, decimal paid, DateOnly dueDay, PaymentSheet? sameCustomerAs = null, string storedStatus = "Outstanding", string paymentRecords = "[]")
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, "Published", adjustmentOf: sameCustomerAs);
        var receivable = new Receivable
        {
            Id = Guid.NewGuid(),
            PaymentSheetId = sheet.Id,
            CustomerId = sheet.CustomerId,
            TotalAmount = total,
            PaidAmount = paid,
            RemainingAmount = total - paid,
            DueDate = ReceivableStatuses.ToStoredDueDate(dueDay),
            Status = storedStatus,
            PaymentRecords = paymentRecords,
        };
        await api.QueryAsync(db =>
        {
            db.Add(receivable);
            return db.SaveChangesAsync();
        });
        return (sheet, receivable);
    }

    private async Task<JsonElement> ListAsync(string query)
    {
        using var client = api.CreateClientAs(Accountant);
        using var response = await client.GetAsync($"/api/v1/receivables?{query}");
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static List<JsonElement> Items(JsonElement body) => [.. body.GetProperty("items").EnumerateArray()];

    private static Guid Id(JsonElement element) => element.GetProperty("id").GetGuid();

    private static string? Text(JsonElement element, string name) => element.GetProperty(name).GetString();

    private static (decimal Total, decimal Paid, decimal Remaining) Amounts(JsonElement element) => (
        element.GetProperty("totalAmount").GetDecimal(),
        element.GetProperty("paidAmount").GetDecimal(),
        element.GetProperty("remainingAmount").GetDecimal());

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
