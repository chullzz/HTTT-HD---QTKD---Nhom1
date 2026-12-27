using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Qtkd.Api.Attachments;
using Qtkd.Api.Billing;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;
using Qtkd.Api.System;
using UglyToad.PdfPig;

namespace Qtkd.Api.Tests.Billing;

/// <summary>TASK-91 (PB-43, UC-16, PAY-06): gửi ký điện tử Bảng thanh toán Đã duyệt.</summary>
[Collection(ApiCollection.Name)]
public sealed class PaymentSheetSigningTests(RealContractApiFactory api)
{
    private static readonly Guid Accountant = IdentitySeed.Users.ThuHuong.Id;

    [Theory]
    [InlineData("Draft")]
    [InlineData("CustomerAgreed")]
    [InlineData("PendingApproval")]
    [InlineData("RevisionRequested")]
    [InlineData("Rejected")]
    public async Task Unapproved_sheet_cannot_be_sent_for_signing(string status)
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, status);
        using var client = api.CreateClientAs(Accountant);

        var preview = (await client.GetFromJsonAsync<PaymentSheetSigningPreviewDto>($"/api/v1/signing/payment-sheets/{sheet.Id}/preview"))!;
        using var response = await SendAsync(client, sheet);

        Assert.False(preview.CanSend);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(await HasSessionAsync(sheet.Id));
    }

    [Fact]
    public async Task Send_creates_session_and_moves_sheet_to_signing_and_replay_returns_the_same_session()
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, "Approved");
        using var factory = WithProvider(shouldFail: false);
        using var client = factory.CreateClientAs(Accountant);
        var key = Guid.NewGuid().ToString("N");

        var preview = (await client.GetFromJsonAsync<PaymentSheetSigningPreviewDto>($"/api/v1/signing/payment-sheets/{sheet.Id}/preview"))!;
        Assert.True(preview.CanSend, preview.CannotSendReason);
        Assert.Contains(preview.DirectorCandidates, d => d.UserId == IdentitySeed.Users.DucHung.Id);
        Assert.NotEmpty(preview.CustomerCandidates);

        using var response = await SendAsync(client, sheet, key);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sent = (await response.Content.ReadFromJsonAsync<SendContractForSigningResultDto>())!;
        Assert.False(sent.DispatchPending, sent.Session.FailureReason);
        Assert.Equal(EsignSessionStatuses.Signing, sent.Session.Status);
        Assert.Equal("PaymentSheet", sent.Session.DocumentType);
        Assert.Equal([EsignSignerParties.Director, EsignSignerParties.Customer], sent.Session.Rounds.Select(r => r.Party));

        var after = await LoadAsync(sheet.Id);
        Assert.Equal(("Signing", sheet.Version + 1), (after.Status, after.Version));
        Assert.True(await api.QueryAsync(db => db.Set<SystemAuditLog>().AnyAsync(l =>
            l.EntityId == sheet.Id && l.StatusBefore == "Approved" && l.StatusAfter == "Signing")));

        // Bản PDF ký phải mang nội dung thật của Bảng thanh toán.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await using var stream = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>().OpenRead(sent.Session.PdfFilePath)!;
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            using var pdf = PdfDocument.Open(buffer.ToArray());
            var text = string.Concat(pdf.GetPages().Select(p => p.Text));
            Assert.Contains(sheet.Code, text);
            Assert.Contains("21.700.000", text);
        }

        using var replay = await SendAsync(client, sheet, key);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(sent.Session.Id, (await replay.Content.ReadFromJsonAsync<SendContractForSigningResultDto>())!.Session.Id);

        using var second = await SendAsync(client, sheet);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        // Gửi lại hoặc bị chặn không được để dư tệp PDF trên storage.
        Assert.Equal(1, SavedFiles(factory));
    }

    [Fact]
    public async Task Concurrent_sends_create_one_session()
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, "Approved");
        using var factory = WithProvider(shouldFail: false);
        using var client = factory.CreateClientAs(Accountant);

        var responses = await Task.WhenAll(SendAsync(client, sheet), SendAsync(client, sheet));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(1, await api.QueryAsync(db => db.Set<EsignSession>().CountAsync(s => s.DocumentId == sheet.Id)));
        Assert.Equal(1, SavedFiles(factory));
    }

    [Fact]
    public async Task Provider_failure_keeps_the_session_pending_for_retry()
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, "Approved");
        using var factory = WithProvider(shouldFail: true);
        using var client = factory.CreateClientAs(Accountant);

        using var response = await SendAsync(client, sheet);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sent = (await response.Content.ReadFromJsonAsync<SendContractForSigningResultDto>())!;
        Assert.True(sent.DispatchPending);
        Assert.Equal(EsignSessionStatuses.PendingSend, sent.Session.Status);
        Assert.Equal("Signing", (await LoadAsync(sheet.Id)).Status);
    }

    [Fact]
    public async Task Exhausted_dispatch_returns_the_sheet_for_revision()
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, "Approved");
        using var factory = WithProvider(shouldFail: true);
        using var client = factory.CreateClientAs(Accountant);
        using var response = await SendAsync(client, sheet);
        var sessionId = (await response.Content.ReadFromJsonAsync<SendContractForSigningResultDto>())!.Session.Id;

        var lease = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
        var outboxId = await api.QueryAsync(async db =>
        {
            var create = await db.Set<OutboxEvent>().SingleAsync(o =>
                o.RelatedEntityId == sessionId && o.EventType == EsignOutboxEventTypes.CreateTransaction);
            create.Status = OutboxEventStatuses.Processing;
            create.LockedUntil = lease;
            await db.SaveChangesAsync();
            return create.Id;
        });
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<EsignService>().RecordDispatchFailureAsync(
                sessionId, outboxId, lease, "Dịch vụ ký gián đoạn.", retriesExhausted: true, CancellationToken.None));
        }

        var after = await LoadAsync(sheet.Id);
        Assert.Equal("RevisionRequested", after.Status);
        Assert.Contains("Dịch vụ ký gián đoạn.", after.EditReason);
    }

    [Fact]
    public async Task Send_checks_owner_version_and_signer()
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, "Approved");
        using var owner = api.CreateClientAs(Accountant);

        foreach (var other in new[] { IdentitySeed.Users.BaoNgoc.Id, IdentitySeed.Users.DucHung.Id })
        {
            using var client = api.CreateClientAs(other);
            using var forbidden = await SendAsync(client, sheet);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        using var stale = await SendAsync(owner, sheet, version: sheet.Version + 1);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var badSigner = await SendAsync(owner, sheet, directorId: IdentitySeed.Users.QuocMinh.Id);
        Assert.Equal(HttpStatusCode.BadRequest, badSigner.StatusCode);
        Assert.Equal("Approved", (await LoadAsync(sheet.Id)).Status);
        Assert.False(await HasSessionAsync(sheet.Id));
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, PaymentSheet sheet, string? key = null, int? version = null, Guid? directorId = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/signing/payment-sheets/{sheet.Id}/send")
        {
            Content = JsonContent.Create(new SendContractForSigningRequest(
                version ?? sheet.Version,
                directorId ?? IdentitySeed.Users.DucHung.Id,
                "Nguyễn Văn Ký",
                "nguoi.ky@customer.example.com")),
        };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString("N"));
        return await client.SendAsync(request);
    }

    private Task<PaymentSheet> LoadAsync(Guid id) =>
        api.QueryAsync(db => db.Set<PaymentSheet>().AsNoTracking().SingleAsync(s => s.Id == id));

    private Task<bool> HasSessionAsync(Guid sheetId) =>
        api.QueryAsync(db => db.Set<EsignSession>().AnyAsync(s => s.DocumentId == sheetId));

    private WebApplicationFactory<Program> WithProvider(bool shouldFail) =>
        api.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEsignProvider>();
            services.AddSingleton<IEsignProvider>(new StubEsignProvider(shouldFail));
            services.RemoveAll<IAttachmentStorage>();
            services.AddSingleton<IAttachmentStorage>(new CountingStorage(api.Services.GetRequiredService<IAttachmentStorage>()));
        }));

    private static int SavedFiles(WebApplicationFactory<Program> factory) =>
        ((CountingStorage)factory.Services.GetRequiredService<IAttachmentStorage>()).Saved;

    private sealed class CountingStorage(IAttachmentStorage inner) : IAttachmentStorage
    {
        private int _saved;

        public int Saved => _saved;

        public Task<StoredFile> SaveAsync(Guid attachmentId, IFormFile file, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _saved);
            return inner.SaveAsync(attachmentId, file, cancellationToken);
        }

        public void Delete(string storagePath) => inner.Delete(storagePath);

        public Stream? OpenRead(string storagePath) => inner.OpenRead(storagePath);
    }

    private sealed class StubEsignProvider(bool shouldFail) : IEsignProvider
    {
        public bool Enabled => true;

        public Task<string> CreateTransactionAsync(EsignTransactionRequest request, CancellationToken cancellationToken) =>
            shouldFail
                ? throw new HttpRequestException("Dịch vụ ký điện tử tạm thời gián đoạn.")
                : Task.FromResult($"STUB-TX-{request.SessionId:N}");

        public Task CancelTransactionAsync(EsignCancelTransactionRequest request, CancellationToken cancellationToken) => Task.CompletedTask;

        public EsignCallback ReadCallback(byte[] body, IHeaderDictionary headers) => throw new NotSupportedException();
    }
}
