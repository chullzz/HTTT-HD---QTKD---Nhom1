using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Qtkd.Api.Attachments;
using Qtkd.Api.Billing;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Billing;

/// <summary>TASK-95 (PB-47, UC-45): ghi nhận tiền Khách hàng đã thanh toán cho một khoản Công nợ.</summary>
[Collection(ApiCollection.Name)]
public sealed class ReceivablePaymentTests(RealContractApiFactory api)
{
    private const string LegacyPayment = """{"note": "Đợt cũ", "amount": 300, "method": "BankTransfer", "paidAt": "2026-11-05T03:00:00+00:00"}""";
    private static readonly Guid Accountant = IdentitySeed.Users.ThuHuong.Id;
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);

    [Fact]
    public async Task Payment_is_stored_with_document_and_updates_the_debt_at_once()
    {
        var (sheet, receivable) = await SeedAsync(1_000m);
        var paidOn = Today.AddDays(-2);

        using var response = await PayAsync(receivable.Id, Fields("400.50", paidOn, note: " Đợt 1 "), files: [("unc.pdf", "chung-tu")]);

        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var payment = body.GetProperty("payment");
        Assert.Equal((400.50m, Iso(paidOn), "BankTransfer", "UNC-01", "Đợt 1"),
            (payment.GetProperty("amount").GetDecimal(), Text(payment, "paidOn"), Text(payment, "method"), Text(payment, "documentNumber"), Text(payment, "note")));
        Assert.Equal("unc.pdf", Text(Assert.Single(payment.GetProperty("attachments").EnumerateArray()), "fileName"));
        var figures = body.GetProperty("receivable");
        Assert.Equal((400.50m, 599.50m, "PartiallyPaid"),
            (figures.GetProperty("paidAmount").GetDecimal(), figures.GetProperty("remainingAmount").GetDecimal(), Text(figures, "status")));

        var stored = await LoadAsync(receivable.Id);
        Assert.Equal((1_000m, 400.50m, 599.50m, "PartiallyPaid"), (stored.TotalAmount, stored.PaidAmount, stored.RemainingAmount, stored.Status));
        Assert.NotNull(stored.UpdatedAt);
        var record = Assert.Single(ReceivablePaymentRecord.ListFromJson(stored.PaymentRecords));
        Assert.Equal((Accountant, new DateTimeOffset(paidOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)), (record.RecordedBy!.Value, record.PaidAt));
        Assert.Equal(sheet.Id, stored.PaymentSheetId);

        // Tệp chứng từ tải lại được, và Khách hàng được phép xem (UC-62).
        var file = Assert.Single(record.Attachments!);
        Assert.True(AttachmentVisibilities.IsCustomerVisible(file));
        var portalView = Assert.Single(ReceivablePaymentRecordParser.Parse(stored.PaymentRecords));
        Assert.Equal((record.Id, paidOn, 400.50m, "UNC-01", file.Id),
            (portalView.Id, portalView.PaidDay, portalView.Amount, portalView.DocumentNumber, Assert.Single(portalView.Attachments).Id));
        using var client = api.CreateClientAs(Accountant);
        Assert.Equal("chung-tu", await client.GetStringAsync($"/api/v1/receivables/{receivable.Id}/payments/attachments/{file.Id}"));
        var raw = body.GetRawText();
        Assert.DoesNotContain(file.StoragePath, raw);
        Assert.DoesNotContain("requestHash", raw);
    }

    [Fact]
    public async Task Several_partial_payments_settle_the_debt_and_then_no_more_is_accepted()
    {
        var (_, receivable) = await SeedAsync(1_000m);

        using var first = await PayAsync(receivable.Id, Fields("600"));
        Assert.Equal(("PartiallyPaid", 600m, 400m), Figures(await LoadAsync(receivable.Id)));
        using var second = await PayAsync(receivable.Id, Fields("400", document: "UNC-02", method: "Cash"));
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(("Settled", 1_000m, 0m), Figures(await LoadAsync(receivable.Id)));

        using var extra = await PayAsync(receivable.Id, Fields("0.01"));
        Assert.Contains("đã thanh toán đủ", await AssertFieldErrorAsync(extra, "amount"));
        Assert.Equal(2, (await RecordsAsync(receivable.Id)).Count);
    }

    [Fact]
    public async Task Amount_over_the_remaining_debt_is_rejected_with_the_current_debt()
    {
        var (_, receivable) = await SeedAsync(1_000m, 250m);
        using var factory = WithStorage(out var storage);

        using var response = await PayAsync(receivable.Id, Fields("750.01"), files: [("unc.pdf", "x")], factory: factory);

        Assert.Contains("750 VND", await AssertFieldErrorAsync(response, "amount"));
        Assert.Equal(750m, (await ReadJsonAsync(response)).GetProperty("remainingAmount").GetDecimal());
        Assert.Empty(storage.Saved);
        await AssertUntouchedAsync(receivable);
    }

    [Theory]
    [InlineData("amount", null)]
    [InlineData("amount", "0")]
    [InlineData("amount", "-5")]
    [InlineData("amount", "1.005")]
    [InlineData("amount", "1.500.000")]
    [InlineData("amount", "1,5")]
    [InlineData("amount", "abc")]
    [InlineData("paidAt", null)]
    [InlineData("paidAt", "31/12/2026")]
    [InlineData("method", null)]
    [InlineData("method", "Bitcoin")]
    [InlineData("documentNumber", "  ")]
    public async Task Missing_or_invalid_field_is_reported_on_that_field(string field, string? value)
    {
        var (_, receivable) = await SeedAsync(1_000_000m);
        var fields = Fields("100");
        fields[field] = value;

        using var response = await PayAsync(receivable.Id, fields);

        await AssertFieldErrorAsync(response, field);
        await AssertUntouchedAsync(receivable);
    }

    [Fact]
    public async Task Invalid_or_too_many_files_are_rejected()
    {
        var (_, receivable) = await SeedAsync(1_000m);

        using var wrongType = await PayAsync(receivable.Id, Fields("100"), files: [("virus.exe", "x")]);
        Assert.Contains("sai định dạng", await AssertFieldErrorAsync(wrongType, "files"));
        using var tooMany = await PayAsync(receivable.Id, Fields("100"), files: [.. Enumerable.Range(1, 11).Select(i => ($"{i}.pdf", "x"))]);
        Assert.Contains("tối đa 10 tệp", await AssertFieldErrorAsync(tooMany, "files"));
        await AssertUntouchedAsync(receivable);
    }

    [Fact]
    public async Task Payment_date_follows_the_vietnam_calendar_day()
    {
        var (_, receivable) = await SeedAsync(1_000m);
        // 17:30 UTC ngày 14/12 là 00:30 ngày 15/12 giờ Việt Nam.
        using var factory = api.WithWebHostBuilder(b => b.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(new FixedClock(new(2026, 12, 14, 17, 30, 0, TimeSpan.Zero)));
        }));

        using var tomorrow = await PayAsync(receivable.Id, Fields("100", new DateOnly(2026, 12, 16)), factory: factory);
        Assert.Contains("tương lai", await AssertFieldErrorAsync(tomorrow, "paidAt"));
        using var today = await PayAsync(receivable.Id, Fields("100", new DateOnly(2026, 12, 15)), factory: factory);
        Assert.Equal(HttpStatusCode.Created, today.StatusCode);
    }

    [Fact]
    public async Task Resending_the_same_key_returns_the_first_payment_and_changed_content_conflicts()
    {
        var (_, receivable) = await SeedAsync(1_000m);
        var key = Guid.NewGuid();
        (string, string)[] files = [("unc.pdf", "noi-dung")];

        using var first = await PayAsync(receivable.Id, Fields("1000"), key, files);
        // Khoản đã hết nợ, nhưng gửi lại vẫn phải trả kết quả cũ thay vì báo vượt số còn nợ.
        using var replay = await PayAsync(receivable.Id, Fields("1000.00"), key, files);
        using var otherAmount = await PayAsync(receivable.Id, Fields("999"), key, files);
        using var otherFile = await PayAsync(receivable.Id, Fields("1000"), key, [("unc.pdf", "khac")]);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.OK), (first.StatusCode, replay.StatusCode));
        Assert.Equal(await PaymentIdAsync(first), await PaymentIdAsync(replay));
        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict), (otherAmount.StatusCode, otherFile.StatusCode));
        Assert.Single(await RecordsAsync(receivable.Id));
        Assert.Single(await AuditsAsync(receivable.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("khong-phai-uuid")]
    public async Task Idempotency_key_must_be_a_uuid(string? key)
    {
        var (_, receivable) = await SeedAsync(1_000m);
        using var client = api.CreateClientAs(Accountant);
        using var request = new HttpRequestMessage(HttpMethod.Post, Url(receivable.Id)) { Content = Form(Fields("100"), []) };
        if (key is not null) request.Headers.Add("Idempotency-Key", key);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertUntouchedAsync(receivable);
    }

    [Fact]
    public async Task Concurrent_resends_of_one_key_record_one_payment()
    {
        var (_, receivable) = await SeedAsync(1_000m);
        var key = Guid.NewGuid();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => PayAsync(receivable.Id, Fields("100"), key)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(("PartiallyPaid", 100m, 900m), Figures(await LoadAsync(receivable.Id)));
        Assert.Single(await RecordsAsync(receivable.Id));
    }

    [Fact]
    public async Task Concurrent_payments_never_exceed_the_debt_or_lose_a_payment()
    {
        var (_, receivable) = await SeedAsync(1_000m);

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => PayAsync(receivable.Id, Fields("300", document: $"UNC-{i}"))));

        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
        Assert.Equal(("PartiallyPaid", 900m, 100m), Figures(await LoadAsync(receivable.Id)));
        Assert.Equal([300m, 300m, 300m], (await RecordsAsync(receivable.Id)).Select(r => r.Amount));
    }

    [Fact]
    public async Task Each_payment_writes_one_audit_log_with_figures_before_and_after()
    {
        var (sheet, receivable) = await SeedAsync(1_000m, 200m);

        using var response = await PayAsync(receivable.Id, Fields("300"));

        var log = Assert.Single(await AuditsAsync(receivable.Id));
        Assert.Equal((Accountant, "RecordCustomerPayment", "Receivable", sheet.Code, "PartiallyPaid", "PartiallyPaid"),
            (log.UserId!.Value, log.Action, log.EntityType, log.EntityCode, log.StatusBefore, log.StatusAfter));
        using var changes = JsonDocument.Parse(log.ChangesJson!);
        decimal Figure(string name, string moment) => changes.RootElement.GetProperty(name).GetProperty(moment).GetDecimal();
        Assert.Equal((200m, 500m), (Figure("paidAmount", "before"), Figure("paidAmount", "after")));
        Assert.Equal((800m, 500m), (Figure("remainingAmount", "before"), Figure("remainingAmount", "after")));
        Assert.Equal((300m, "UNC-01"), (changes.RootElement.GetProperty("amount").GetDecimal(), Text(changes.RootElement, "documentNumber")));
    }

    [Fact]
    public async Task Failure_while_saving_keeps_the_debt_and_removes_the_files()
    {
        var (_, receivable) = await SeedAsync(1_000m);
        using var recording = WithStorage(out var storage);
        using var factory = WithInterceptor(recording, new FailingSaveInterceptor());

        using var response = await PayAsync(receivable.Id, Fields("100"), files: [("a.pdf", "a"), ("b.pdf", "b")], factory: factory);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(2, storage.Saved.Count);
        Assert.Equal(storage.Saved, storage.Deleted);
        await AssertUntouchedAsync(receivable);
    }

    [Fact]
    public async Task Connection_lost_after_commit_keeps_the_files_and_the_retry_does_not_record_twice()
    {
        var (_, receivable) = await SeedAsync(1_000m);
        var key = Guid.NewGuid();
        (string, string)[] files = [("unc.pdf", "x")];
        using var recording = WithStorage(out var storage);
        using var factory = WithInterceptor(recording, new LostCommitAckInterceptor());

        using var lost = await PayAsync(receivable.Id, Fields("100"), key, files, factory);
        using var retry = await PayAsync(receivable.Id, Fields("100"), key, files);

        Assert.Equal((HttpStatusCode.InternalServerError, HttpStatusCode.OK), (lost.StatusCode, retry.StatusCode));
        Assert.Empty(storage.Deleted);
        Assert.Equal(("PartiallyPaid", 100m, 900m), Figures(await LoadAsync(receivable.Id)));
        Assert.Single(await RecordsAsync(receivable.Id));
    }

    [Fact]
    public async Task Overdue_debt_accepts_payments_and_older_records_are_kept_unchanged()
    {
        var (_, receivable) = await SeedAsync(1_000m, 300m, Today.AddDays(-10), $"[{LegacyPayment}]", status: "Overdue");

        using var partial = await PayAsync(receivable.Id, Fields("200"));

        // Database lưu Thanh toán một phần; Quá hạn chỉ tính lúc đọc (UC-44).
        var figures = (await partial.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("receivable");
        Assert.Equal("Overdue", Text(figures, "status"));
        var stored = await LoadAsync(receivable.Id);
        Assert.Equal(("PartiallyPaid", 500m, 500m), Figures(stored));
        using var records = JsonDocument.Parse(stored.PaymentRecords);
        using var legacy = JsonDocument.Parse(LegacyPayment);
        Assert.Equal(2, records.RootElement.GetArrayLength());
        Assert.True(JsonElement.DeepEquals(legacy.RootElement, records.RootElement[0]));
    }

    [Fact]
    public async Task Permission_and_receivable_are_checked()
    {
        var (_, receivable) = await SeedAsync(1_000m);
        var (_, other) = await SeedAsync(1_000m);

        using var forbidden = await PayAsync(receivable.Id, Fields("100"), user: IdentitySeed.Users.MinhHoang.Id);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        await AssertUntouchedAsync(receivable);
        using var missing = await PayAsync(Guid.NewGuid(), Fields("100"));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        using var paid = await PayAsync(receivable.Id, Fields("100"), files: [("unc.pdf", "x")]);
        var fileId = Assert.Single(Assert.Single(await RecordsAsync(receivable.Id)).Attachments!).Id;
        using var accountant = api.CreateClientAs(Accountant);
        using var operations = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await accountant.GetAsync($"{Url(other.Id)}/attachments/{fileId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await operations.GetAsync($"{Url(receivable.Id)}/attachments/{fileId}")).StatusCode);
    }

    private static string Url(Guid receivableId) => $"/api/v1/receivables/{receivableId}/payments";

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? Text(JsonElement element, string name) => element.GetProperty(name).GetString();

    private static (string, decimal, decimal) Figures(Receivable r) => (r.Status, r.PaidAmount, r.RemainingAmount);

    private static Dictionary<string, string?> Fields(
        string amount, DateOnly? paidOn = null, string document = "UNC-01", string method = "BankTransfer", string? note = null) => new()
        {
            ["amount"] = amount,
            ["paidAt"] = Iso(paidOn ?? Today),
            ["method"] = method,
            ["documentNumber"] = document,
            ["note"] = note,
        };

    private static MultipartFormDataContent Form(Dictionary<string, string?> fields, (string Name, string Content)[] files)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields)
        {
            if (value is not null) form.Add(new StringContent(value), name);
        }

        foreach (var (name, content) in files)
        {
            var file = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "files", name);
        }

        return form;
    }

    private async Task<HttpResponseMessage> PayAsync(
        Guid receivableId,
        Dictionary<string, string?> fields,
        Guid? key = null,
        (string Name, string Content)[]? files = null,
        WebApplicationFactory<Program>? factory = null,
        Guid? user = null)
    {
        using var client = (factory ?? api).CreateClientAs(user ?? Accountant);
        using var request = new HttpRequestMessage(HttpMethod.Post, Url(receivableId)) { Content = Form(fields, files ?? []) };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString());
        return await client.SendAsync(request);
    }

    private static async Task<string> AssertFieldErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        var errors = (await ReadJsonAsync(response)).GetProperty("errors");
        Assert.Equal(field, Assert.Single(errors.EnumerateObject()).Name);
        return errors.GetProperty(field)[0].GetString()!;
    }

    // Đọc qua chuỗi để gọi được nhiều lần trên cùng một phản hồi.
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

    private static async Task<Guid> PaymentIdAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("payment").GetProperty("id").GetGuid();

    private async Task<(PaymentSheet Sheet, Receivable Receivable)> SeedAsync(
        decimal total, decimal paid = 0m, DateOnly? dueDate = null, string records = "[]", string? status = null)
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, "Published");
        var receivable = new Receivable
        {
            Id = Guid.NewGuid(),
            PaymentSheetId = sheet.Id,
            CustomerId = sheet.CustomerId,
            TotalAmount = total,
            PaidAmount = paid,
            RemainingAmount = total - paid,
            DueDate = ReceivableStatuses.ToStoredDueDate(dueDate ?? Today.AddDays(30)),
            Status = status ?? (paid > 0 ? "PartiallyPaid" : "Outstanding"),
            PaymentRecords = records,
        };
        await api.QueryAsync(db =>
        {
            db.Add(receivable);
            return db.SaveChangesAsync();
        });
        return (sheet, receivable);
    }

    private Task<Receivable> LoadAsync(Guid id) => api.QueryAsync(db => db.Set<Receivable>().AsNoTracking().SingleAsync(r => r.Id == id));

    private async Task<List<ReceivablePaymentRecord>> RecordsAsync(Guid id) =>
        ReceivablePaymentRecord.ListFromJson((await LoadAsync(id)).PaymentRecords);

    /// <summary>Nhật ký của khoản Công nợ, trừ dòng tự động ghi khi test tạo dữ liệu.</summary>
    private Task<List<SystemAuditLog>> AuditsAsync(Guid id) =>
        api.QueryAsync(db => db.Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.EntityId == id && l.Action != "CreateReceivable").ToListAsync());

    private async Task AssertUntouchedAsync(Receivable seeded)
    {
        var current = await LoadAsync(seeded.Id);
        Assert.Equal((Figures(seeded), seeded.PaymentRecords), (Figures(current), current.PaymentRecords));
        Assert.Empty(await AuditsAsync(seeded.Id));
    }

    private WebApplicationFactory<Program> WithStorage(out RecordingStorage storage)
    {
        var recording = storage = new RecordingStorage(api.Services.GetRequiredService<IAttachmentStorage>());
        return api.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IAttachmentStorage>();
            services.AddSingleton<IAttachmentStorage>(recording);
        }));
    }

    private static WebApplicationFactory<Program> WithInterceptor(WebApplicationFactory<Program> factory, IInterceptor interceptor) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(interceptor))));

    private sealed class RecordingStorage(IAttachmentStorage inner) : IAttachmentStorage
    {
        public List<string> Saved { get; } = [];

        public List<string> Deleted { get; } = [];

        public async Task<StoredFile> SaveAsync(Guid attachmentId, IFormFile file, CancellationToken cancellationToken)
        {
            var stored = await inner.SaveAsync(attachmentId, file, cancellationToken);
            Saved.Add(stored.StoragePath);
            return stored;
        }

        public void Delete(string storagePath)
        {
            Deleted.Add(storagePath);
            inner.Delete(storagePath);
        }

        public Stream? OpenRead(string storagePath) => inner.OpenRead(storagePath);
    }

    /// <summary>Lỗi sau khi câu lệnh ghi đã chạy nhưng transaction chưa commit.</summary>
    private sealed class FailingSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default) =>
            eventData.Context!.ChangeTracker.Entries<Receivable>().Any()
                ? throw new IOException("Lỗi giả lập khi lưu.")
                : ValueTask.FromResult(result);
    }

    /// <summary>Giả lập đứt kết nối ngay sau khi PostgreSQL commit xong.</summary>
    private sealed class LostCommitAckInterceptor : DbTransactionInterceptor
    {
        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default) =>
            throw new IOException("Mất kết nối khi chờ xác nhận commit.");
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
