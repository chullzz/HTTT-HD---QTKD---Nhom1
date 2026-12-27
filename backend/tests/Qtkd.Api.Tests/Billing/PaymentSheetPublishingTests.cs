using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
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
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Billing;

/// <summary>TASK-92 (PB-44, UC-42): phát hành Bảng thanh toán đã ký và tạo Công nợ.</summary>
[Collection(ApiCollection.Name)]
public sealed class PaymentSheetPublishingTests(RealContractApiFactory api)
{
    private static readonly Guid Accountant = IdentitySeed.Users.ThuHuong.Id;
    private static readonly DateOnly TodayInVietnam =
        DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);
    private static readonly string DefaultDueDate = Iso(TodayInVietnam.AddDays(30));

    [Fact]
    public async Task Publishing_stores_the_signed_pdf_and_creates_one_receivable()
    {
        var (sheet, session, pdf) = await SeedSignedAsync();
        await api.QueryAsync(db => db.Set<Contract>().Where(c => c.Id == sheet.ContractId)
            .ExecuteUpdateAsync(u => u.SetProperty(c => c.PaymentTerms, "Thanh toán trong 30 ngày")));
        using var client = api.CreateClientAs(Accountant);

        var before = await client.GetFromJsonAsync<JsonElement>($"/api/v1/payment-sheets/{sheet.Id}");
        Assert.Equal("Thanh toán trong 30 ngày", before.GetProperty("paymentTerms").GetString());
        Assert.Equal(JsonValueKind.Null, before.GetProperty("receivable").ValueKind);
        var signing = before.GetProperty("signing");
        Assert.Equal("Signed", signing.GetProperty("status").GetString());
        Assert.Equal(["Director", "Customer"], signing.GetProperty("rounds").EnumerateArray().Select(r => r.GetProperty("party").GetString()));

        using var response = await PublishAsync(sheet.Id);

        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Published", body.GetProperty("status").GetString());

        var receivable = Assert.Single(await ReceivablesAsync(sheet.Id));
        Assert.Equal(receivable.Id, body.GetProperty("receivable").GetProperty("id").GetGuid());
        Assert.Equal((sheet.CustomerId, 21_700_000m, 0m, 21_700_000m, "Outstanding", "[]"),
            (receivable.CustomerId, receivable.TotalAmount, receivable.PaidAmount, receivable.RemainingAmount, receivable.Status, receivable.PaymentRecords));
        // Hạn thanh toán là một ngày, lưu 00:00 UTC của đúng ngày đó (UC-44).
        Assert.Equal(DateTimeOffset.Parse($"{DefaultDueDate}T00:00:00Z", CultureInfo.InvariantCulture), receivable.DueDate);

        var after = await LoadAsync(sheet.Id);
        Assert.Equal(("Published", sheet.Version + 1), (after.Status, after.Version));
        Assert.NotNull(after.UpdatedAt);
        var stored = Assert.Single(StoredAttachments.FromJson(after.Attachments));
        Assert.Equal((AttachmentVisibilities.Internal, session.PdfHash, "application/pdf", Accountant),
            (stored.Visibility, stored.ChecksumSha256, stored.ContentType, stored.UploadedById));
        Assert.NotEqual(session.PdfFilePath, stored.StoragePath);
        Assert.Equal(pdf, await ReadStoredAsync(stored.StoragePath));

        Assert.True(await api.QueryAsync(db => db.Set<SystemAuditLog>().AnyAsync(l =>
            l.EntityId == sheet.Id && l.Action == "PublishPaymentSheet" && l.UserId == Accountant
            && l.StatusBefore == "SigningComplete" && l.StatusAfter == "Published")));
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("WaitingCustomer")]
    [InlineData("CustomerAgreed")]
    [InlineData("CustomerDisputed")]
    [InlineData("Reconciled")]
    [InlineData("PendingApproval")]
    [InlineData("RevisionRequested")]
    [InlineData("Rejected")]
    [InlineData("Approved")]
    [InlineData("Signing")]
    [InlineData("Expired")]
    public async Task Sheet_that_is_not_fully_signed_cannot_be_published(string status)
    {
        var (sheet, _, _) = await SeedSignedAsync(status);

        var body = await AssertRejectedAsync(sheet, HttpStatusCode.Conflict);

        Assert.Equal(status, body.GetProperty("currentStatus").GetString());
    }

    [Fact]
    public async Task Publishing_again_returns_the_existing_receivable()
    {
        var (sheet, _, _) = await SeedSignedAsync();
        using var first = await PublishAsync(sheet.Id);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var second = await PublishAsync(sheet.Id, Iso(TodayInVietnam.AddDays(60)));

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var receivable = Assert.Single(await ReceivablesAsync(sheet.Id));
        var body = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(receivable.Id, body.GetProperty("receivable").GetProperty("id").GetGuid());
        Assert.Equal(DefaultDueDate, body.GetProperty("receivable").GetProperty("dueDate").GetString());
        Assert.Equal(sheet.Version + 1, (await LoadAsync(sheet.Id)).Version);
    }

    [Fact]
    public async Task Concurrent_publishes_create_one_receivable_and_one_pdf_copy()
    {
        var (sheet, _, _) = await SeedSignedAsync();
        using var factory = WithStorage(out var storage);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PublishAsync(sheet.Id, factory: factory)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Single(await ReceivablesAsync(sheet.Id));
        Assert.Single(storage.Saved);
        Assert.Single(StoredAttachments.FromJson((await LoadAsync(sheet.Id)).Attachments));
    }

    [Fact]
    public async Task Open_adjustment_blocks_publishing_until_it_is_rejected()
    {
        var (sheet, _, _) = await SeedSignedAsync();
        var adjustment = await PaymentSheetScenario.SeedSheetAsync(api, "PendingApproval", adjustmentOf: sheet);

        var body = await AssertRejectedAsync(sheet, HttpStatusCode.Conflict);
        Assert.Equal(adjustment.Id, body.GetProperty("openAdjustmentId").GetGuid());
        Assert.Equal(adjustment.Code, body.GetProperty("openAdjustmentCode").GetString());

        await SetAsync(adjustment.Id, s => s.Status = "Rejected");
        using var published = await PublishAsync(sheet.Id);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
    }

    [Fact]
    public async Task Cancellation_sheet_is_never_published_but_a_signed_adjustment_is()
    {
        var original = await PaymentSheetScenario.SeedSheetAsync(api, "Expired");
        var (cancellation, _, _) = await SeedSignedAsync(adjustmentOf: original);
        await SetAsync(cancellation.Id, s => s.AdjustmentKind = PaymentSheetAdjustmentKinds.Cancellation);
        await AssertRejectedAsync(cancellation, HttpStatusCode.Conflict);

        await SetAsync(cancellation.Id, s => s.AdjustmentKind = PaymentSheetAdjustmentKinds.Adjustment);
        using var published = await PublishAsync(cancellation.Id);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Single(await ReceivablesAsync(cancellation.Id));
        Assert.Empty(await ReceivablesAsync(original.Id));
    }

    [Theory]
    [InlineData("no-session")]
    [InlineData("session-not-signed")]
    [InlineData("file-missing")]
    [InlineData("file-changed")]
    public async Task Missing_or_altered_signed_pdf_blocks_publishing(string problem)
    {
        var (sheet, session, _) = await SeedSignedAsync();
        await api.QueryAsync(async db =>
        {
            var stored = await db.Set<EsignSession>().SingleAsync(s => s.Id == session.Id);
            if (problem == "no-session") db.Remove(stored);
            if (problem == "session-not-signed") stored.Status = EsignSessionStatuses.Failed;
            if (problem == "file-missing") stored.PdfFilePath = $"2026-12/{Guid.NewGuid():N}.pdf";
            if (problem == "file-changed") stored.PdfHash = new string('0', 64);
            return await db.SaveChangesAsync();
        });
        using var factory = WithStorage(out var storage);

        await AssertRejectedAsync(sheet, HttpStatusCode.Conflict, factory: factory);

        Assert.Empty(storage.Saved);
    }

    [Fact]
    public async Task Failure_while_creating_the_receivable_rolls_back_and_removes_only_the_copy()
    {
        var (sheet, session, pdf) = await SeedSignedAsync();
        await SeedConflictingReceivableAsync(sheet);
        using var factory = WithStorage(out var storage);

        using var response = await PublishAsync(sheet.Id, factory: factory);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var after = await LoadAsync(sheet.Id);
        Assert.Equal(("SigningComplete", sheet.Version, "[]"), (after.Status, after.Version, after.Attachments));
        Assert.Equal(1m, Assert.Single(await ReceivablesAsync(sheet.Id)).TotalAmount);
        Assert.Equal(storage.Saved, storage.Deleted);
        Assert.Single(storage.Deleted);
        Assert.Equal(pdf, await ReadStoredAsync(session.PdfFilePath));
        Assert.False(await api.QueryAsync(db => db.Set<SystemAuditLog>().AnyAsync(l => l.EntityId == sheet.Id && l.Action == "PublishPaymentSheet")));
    }

    [Fact]
    public async Task Failure_to_remove_the_copy_keeps_the_original_error_response()
    {
        var (sheet, _, _) = await SeedSignedAsync();
        await SeedConflictingReceivableAsync(sheet);
        using var factory = WithStorage(out var storage);
        storage.DeleteError = new IOException("Tệp đang bị khóa.");

        using var response = await PublishAsync(sheet.Id, factory: factory);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("chưa có Công nợ nào được tạo", await ReadTitleAsync(response));
        Assert.Single(storage.Deleted);
        Assert.Equal("SigningComplete", (await LoadAsync(sheet.Id)).Status);
        Assert.Equal(1m, Assert.Single(await ReceivablesAsync(sheet.Id)).TotalAmount);
    }

    [Fact]
    public async Task Connection_lost_after_commit_keeps_the_published_pdf()
    {
        var (sheet, _, pdf) = await SeedSignedAsync();
        using var recording = WithStorage(out var storage);
        using var factory = recording.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(new LostCommitAckInterceptor()))));

        using var response = await PublishAsync(sheet.Id, factory: factory);

        // PostgreSQL đã commit nhưng ứng dụng không nhận được xác nhận: không được nói là chưa tạo Công nợ.
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("Chưa xác nhận được kết quả", await ReadTitleAsync(response));
        Assert.Empty(storage.Deleted);
        Assert.Equal("Published", (await LoadAsync(sheet.Id)).Status);

        using var client = api.CreateClientAs(Accountant);
        Assert.Equal(pdf, await client.GetByteArrayAsync($"/api/v1/payment-sheets/{sheet.Id}/signed-pdf"));
        using var retry = await PublishAsync(sheet.Id);
        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);
        Assert.Single(await ReceivablesAsync(sheet.Id));
    }

    [Fact]
    public async Task Due_date_is_checked_after_permission_and_status()
    {
        var yesterday = Iso(TodayInVietnam.AddDays(-1));
        var (sheet, _, _) = await SeedSignedAsync();
        await AssertRejectedAsync(sheet, HttpStatusCode.Forbidden, yesterday, IdentitySeed.Users.BaoNgoc.Id);

        using var published = await PublishAsync(sheet.Id);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        // Gửi lại sau nửa đêm với hạn cũ vẫn phải biết bảng đã phát hành.
        using var again = await PublishAsync(sheet.Id, yesterday);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        using var unknown = await PublishAsync(Guid.NewGuid(), yesterday);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Due_date_is_required_well_formed_and_not_before_today_in_vietnam()
    {
        var (sheet, _, _) = await SeedSignedAsync();
        foreach (var dueDate in new[] { null, "", "31/12/2030", "2030-02-30", Iso(TodayInVietnam.AddDays(-1)) })
        {
            var body = await AssertRejectedAsync(sheet, HttpStatusCode.BadRequest, dueDate: dueDate);
            Assert.NotEmpty(body.GetProperty("errors").GetProperty("dueDate").EnumerateArray());
        }

        using var today = await PublishAsync(sheet.Id, Iso(TodayInVietnam));
        Assert.Equal(HttpStatusCode.OK, today.StatusCode);
        Assert.Equal("Outstanding",
            (await today.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("receivable").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Due_date_uses_the_vietnam_day_before_seven_in_the_morning()
    {
        // 01:00 ngày 02/03/2031 giờ Việt Nam, UTC vẫn là ngày 01/03.
        var clock = new FixedClock(new DateTimeOffset(2031, 3, 1, 18, 0, 0, TimeSpan.Zero));
        using var factory = api.WithWebHostBuilder(b => b.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        await using var scope = factory.Services.CreateAsyncScope();
        var (sheet, _, _) = await SeedSignedAsync();
        var service = ActivatorUtilities.CreateInstance<PaymentSheetPublishingService>(scope.ServiceProvider, new StubUser(Accountant));

        Assert.Equal(400, (await service.PublishAsync(sheet.Id, "2031-03-01", null, CancellationToken.None)).StatusCode);
        Assert.Equal(200, (await service.PublishAsync(sheet.Id, "2031-03-02", null, CancellationToken.None)).StatusCode);
    }

    [Fact]
    public async Task Only_the_creator_with_permission_can_publish()
    {
        var (sheet, _, _) = await SeedSignedAsync();
        // Bảo Ngọc có Settlement.Create nhưng không lập bảng; Đức Hùng chỉ có quyền xem.
        await AssertRejectedAsync(sheet, HttpStatusCode.Forbidden, userId: IdentitySeed.Users.BaoNgoc.Id);
        await AssertRejectedAsync(sheet, HttpStatusCode.Forbidden, userId: IdentitySeed.Users.DucHung.Id);

        using var unknown = await PublishAsync(Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Zero_total_creates_a_settled_receivable()
    {
        var (sheet, _, _) = await SeedSignedAsync();
        await SetAsync(sheet.Id, s => s.Subtotal = s.TotalTax = s.GrandTotal = 0m);

        using var response = await PublishAsync(sheet.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var receivable = Assert.Single(await ReceivablesAsync(sheet.Id));
        Assert.Equal((0m, 0m, "Settled"), (receivable.TotalAmount, receivable.RemainingAmount, receivable.Status));
    }

    [Fact]
    public async Task Signed_pdf_download_returns_the_signed_file_among_other_attachments()
    {
        var (sheet, _, pdf) = await SeedSignedAsync();
        // UC-40 lưu tệp đối soát vào cùng cột Attachments.
        var reconciliation = new StoredAttachment(
            Guid.NewGuid(), $"{sheet.Code}.pdf", "application/pdf", 3, new string('a', 64), "2026-12/doi-soat.pdf", Accountant, DateTimeOffset.UtcNow);
        await SetAsync(sheet.Id, s => s.Attachments = StoredAttachments.ToJson([reconciliation]));
        using var viewer = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var url = $"/api/v1/payment-sheets/{sheet.Id}/signed-pdf";

        using var beforePublish = await viewer.GetAsync(url);
        Assert.Equal(HttpStatusCode.NotFound, beforePublish.StatusCode);

        using var published = await PublishAsync(sheet.Id);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Equal(2, StoredAttachments.FromJson((await LoadAsync(sheet.Id)).Attachments).Count);

        using var download = await viewer.GetAsync(url);
        Assert.Equal((HttpStatusCode.OK, "application/pdf"), (download.StatusCode, download.Content.Headers.ContentType?.MediaType));
        Assert.Equal(pdf, await download.Content.ReadAsByteArrayAsync());
        Assert.Contains(sheet.Code, download.Content.Headers.ContentDisposition?.FileName);

        using var outsider = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);
        using var forbidden = await outsider.GetAsync(url);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var unknown = await viewer.GetAsync($"/api/v1/payment-sheets/{Guid.NewGuid()}/signed-pdf");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Customer_portal_shows_the_signed_pdf_once_after_publishing()
    {
        var (sheet, session, _) = await SeedSignedAsync();
        using var published = await PublishAsync(sheet.Id);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = new CustomerAccount
        {
            Id = Guid.NewGuid(),
            Email = $"{Guid.NewGuid():N}@example.com",
            PasswordHash = "hash",
            CompanyName = "Khách hàng Test",
            TaxCode = "0312345678",
            ContactName = "Người đại diện",
            CustomerId = sheet.CustomerId,
            Status = "Active",
        };
        db.Add(account);
        await db.SaveChangesAsync();
        var portal = await scope.ServiceProvider.GetRequiredService<CustomerPortalPaymentSheetsService>()
            .GetDetailAsync(sheet.CustomerId, account.Id, account.Email, null, sheet.Id, CancellationToken.None);

        Assert.Equal(session.Id, Assert.Single(portal.Data!.Attachments).Id);
    }

    [Theory]
    [InlineData(0, 100, "2026-01-01", "Settled")]
    [InlineData(60, 40, "2026-06-14", "Overdue")]
    [InlineData(100, 0, "2026-06-14", "Overdue")]
    [InlineData(100, 0, "2026-06-15", "Outstanding")]
    [InlineData(60, 40, "2026-06-15", "PartiallyPaid")]
    public void Receivable_status_is_resolved_when_reading(int remaining, int paid, string dueDate, string expected)
    {
        // 23:30 ngày 14/06 UTC là 06:30 ngày 15/06 giờ Việt Nam.
        var now = new DateTimeOffset(2026, 6, 14, 23, 30, 0, TimeSpan.Zero);
        var due = DateTimeOffset.Parse($"{dueDate}T00:00:00Z", CultureInfo.InvariantCulture);

        Assert.Equal(expected, ReceivableStatuses.Resolve(remaining, paid, due, now));
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Bảng thanh toán kèm Phiên ký thành công và bản PDF cố định thật trên storage.</summary>
    private async Task<(PaymentSheet Sheet, EsignSession Session, byte[] Pdf)> SeedSignedAsync(
        string status = "SigningComplete", PaymentSheet? adjustmentOf = null)
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, status, adjustmentOf);
        var pdf = Encoding.UTF8.GetBytes($"%PDF-1.7 {sheet.Code} {Guid.NewGuid()}");
        using var stream = new MemoryStream(pdf);
        var stored = await api.Services.GetRequiredService<IAttachmentStorage>().SaveAsync(
            Guid.NewGuid(), new FormFile(stream, 0, pdf.Length, "file", $"{sheet.Code}.pdf"), CancellationToken.None);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(pdf)), stored.ChecksumSha256);

        var signedAt = DateTimeOffset.UtcNow.AddHours(-1);
        var session = new EsignSession
        {
            Id = Guid.NewGuid(),
            DocumentType = "PaymentSheet",
            DocumentId = sheet.Id,
            PdfFilePath = stored.StoragePath,
            PdfHash = stored.ChecksumSha256,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Status = EsignSessionStatuses.Signed,
            SignRounds = JsonSerializer.Serialize(new EsignSignRoundItem[]
            {
                new(1, EsignSignerParties.Director, "Phạm Đức Hùng", "duchung@abc.local", IdentitySeed.Users.DucHung.Id, "Signed", signedAt),
                new(2, EsignSignerParties.Customer, "Nguyễn Văn Ký", "khach@example.com", null, "Signed", signedAt.AddMinutes(30)),
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            CreatedBy = Accountant,
        };
        await api.QueryAsync(db =>
        {
            db.Add(session);
            return db.SaveChangesAsync();
        });
        return (sheet, session, pdf);
    }

    private async Task<HttpResponseMessage> PublishAsync(
        Guid sheetId, string? dueDate = "default", Guid? userId = null, WebApplicationFactory<Program>? factory = null)
    {
        using var client = (factory ?? api).CreateClientAs(userId ?? Accountant);
        return await client.PostAsJsonAsync(
            $"/api/v1/payment-sheets/{sheetId}/publish", new { dueDate = dueDate == "default" ? DefaultDueDate : dueDate });
    }

    /// <summary>Bị từ chối thì bảng, tệp đính kèm và Công nợ giữ nguyên.</summary>
    private async Task<JsonElement> AssertRejectedAsync(
        PaymentSheet sheet, HttpStatusCode expected, string? dueDate = "default", Guid? userId = null, WebApplicationFactory<Program>? factory = null)
    {
        var before = await LoadAsync(sheet.Id);
        using var response = await PublishAsync(sheet.Id, dueDate, userId, factory);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"{(int)response.StatusCode} {text}");

        var after = await LoadAsync(sheet.Id);
        Assert.Equal((before.Status, before.Version, before.Attachments), (after.Status, after.Version, after.Attachments));
        Assert.Empty(await ReceivablesAsync(sheet.Id));
        return text.StartsWith('{') ? JsonSerializer.Deserialize<JsonElement>(text) : default;
    }

    /// <summary>Dòng Công nợ có sẵn làm unique index ix_receivables_payment_sheet_id từ chối lần ghi (UC-42 A6).</summary>
    private Task<int> SeedConflictingReceivableAsync(PaymentSheet sheet) =>
        api.QueryAsync(db =>
        {
            db.Add(new Receivable
            {
                Id = Guid.NewGuid(),
                PaymentSheetId = sheet.Id,
                CustomerId = sheet.CustomerId,
                TotalAmount = 1m,
                RemainingAmount = 1m,
                DueDate = DateTimeOffset.UtcNow,
            });
            return db.SaveChangesAsync();
        });

    private static async Task<string?> ReadTitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString();

    private Task<PaymentSheet> LoadAsync(Guid id) =>
        api.QueryAsync(db => db.Set<PaymentSheet>().AsNoTracking().SingleAsync(s => s.Id == id));

    private Task<List<Receivable>> ReceivablesAsync(Guid sheetId) =>
        api.QueryAsync(db => db.Set<Receivable>().AsNoTracking().Where(r => r.PaymentSheetId == sheetId).ToListAsync());

    private Task<int> SetAsync(Guid sheetId, Action<PaymentSheet> change) =>
        api.QueryAsync(async db =>
        {
            change(await db.Set<PaymentSheet>().SingleAsync(s => s.Id == sheetId));
            return await db.SaveChangesAsync();
        });

    private async Task<byte[]> ReadStoredAsync(string path)
    {
        await using var stream = api.Services.GetRequiredService<IAttachmentStorage>().OpenRead(path)!;
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return buffer.ToArray();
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

    private sealed class RecordingStorage(IAttachmentStorage inner) : IAttachmentStorage
    {
        public List<string> Saved { get; } = [];

        public List<string> Deleted { get; } = [];

        public Exception? DeleteError { get; set; }

        public async Task<StoredFile> SaveAsync(Guid attachmentId, IFormFile file, CancellationToken cancellationToken)
        {
            var stored = await inner.SaveAsync(attachmentId, file, cancellationToken);
            lock (Saved) Saved.Add(stored.StoragePath);
            return stored;
        }

        public void Delete(string storagePath)
        {
            lock (Deleted) Deleted.Add(storagePath);
            if (DeleteError is not null) throw DeleteError;
            inner.Delete(storagePath);
        }

        public Stream? OpenRead(string storagePath) => inner.OpenRead(storagePath);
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

    private sealed class StubUser(Guid id) : ICurrentUser
    {
        public Guid Id => id;
        public string FullName => "Kế toán";
        public string DepartmentCode => "KE_TOAN";
        public string RoleCode => "NV_KE_TOAN";
        public IReadOnlyList<string> PermissionCodes => [Permissions.SettlementView, Permissions.SettlementCreate];
        public Guid? SessionId => null;
    }
}
