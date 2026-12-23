using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.System;

/// <summary>
/// Kiểm thử đơn vị (không cần DB) cho cấu hình Outbox Event retry và ký/xác thực HMAC-SHA256 webhook (TASK-62, APR-07, ADR 0015).
/// </summary>
public sealed class OutboxOptionsAndSignatureTests
{
    private const string TestWebhookSigningKey = "test-only-mock-webhook-signing-key-0001"; // gitleaks:allow

    [Fact]
    public void Outbox_options_calculates_exponential_backoff_and_enforces_max_retries()
    {
        var options = new OutboxOptions
        {
            MaxRetries = 3,
            InitialRetryDelaySeconds = 5,
            BackoffMultiplier = 2.0,
            MaxRetryDelaySeconds = 15,
            PollingIntervalSeconds = 5,
            BatchSize = 20,
        };

        options.Validate();

        Assert.True(options.CanRetry(0));
        Assert.True(options.CanRetry(2));
        Assert.False(options.CanRetry(3));

        Assert.Equal(TimeSpan.FromSeconds(5), options.GetRetryDelay(1));
        Assert.Equal(TimeSpan.FromSeconds(10), options.GetRetryDelay(2));
        Assert.Equal(TimeSpan.FromSeconds(15), options.GetRetryDelay(3)); // bị chặn ở MaxRetryDelaySeconds
        Assert.Equal(TimeSpan.FromSeconds(15), options.GetRetryDelay(4));

        Assert.Throws<ArgumentOutOfRangeException>(() => options.CanRetry(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => options.GetRetryDelay(0));
    }

    [Fact]
    public void Outbox_options_validation_rejects_invalid_values()
    {
        Assert.Throws<InvalidOperationException>(() => new OutboxOptions { MaxRetries = -1 }.Validate());
        Assert.Throws<InvalidOperationException>(() => new OutboxOptions { InitialRetryDelaySeconds = 0 }.Validate());
        Assert.Throws<InvalidOperationException>(() => new OutboxOptions { BackoffMultiplier = 0.5 }.Validate());
        Assert.Throws<InvalidOperationException>(() => new OutboxOptions { InitialRetryDelaySeconds = 30, MaxRetryDelaySeconds = 10 }.Validate());
        Assert.Throws<InvalidOperationException>(() => new OutboxOptions { PollingIntervalSeconds = 0 }.Validate());
        Assert.Throws<InvalidOperationException>(() => new OutboxOptions { BatchSize = 0 }.Validate());
    }

    [Fact]
    public void Outbox_options_validates_lease_duration_and_lists_signing_event_types()
    {
        var defaults = new OutboxOptions();
        Assert.Equal(60, defaults.LeaseDurationSeconds);
        Assert.Throws<InvalidOperationException>(() => new OutboxOptions { LeaseDurationSeconds = 0 }.Validate());
        Assert.Equal(
            [EsignOutboxEventTypes.CreateTransaction, EsignOutboxEventTypes.CancelTransaction, EsignOutboxEventTypes.SendNotification],
            EsignOutboxEventTypes.All);
    }

    [Fact]
    public void Webhook_signature_verifies_valid_hmac_and_rejects_tampered_payload()
    {
        const string payload = """{"eventId":"evt-1","sessionId":"51000000-0000-0000-0000-000000000003"}""";
        var signature = EsignWebhookSignature.ComputeSignature(payload, TestWebhookSigningKey);

        Assert.StartsWith(EsignWebhookSignature.Prefix, signature);
        Assert.True(EsignWebhookSignature.VerifySignature(payload, signature, TestWebhookSigningKey));
        Assert.False(EsignWebhookSignature.VerifySignature(payload + " ", signature, TestWebhookSigningKey));
        Assert.False(EsignWebhookSignature.VerifySignature(payload, signature, "wrong-signing-key-value-1234"));
        Assert.False(EsignWebhookSignature.VerifySignature(payload, null, TestWebhookSigningKey));
    }
}

/// <summary>
/// Kiểm thử tích hợp hạ tầng Mock Webhook ký điện tử trên PostgreSQL thật (TASK-62, ADR 0015).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OutboxAndMockWebhookTests : IAsyncLifetime
{
    private const string TestWebhookSigningKey = "test-only-mock-webhook-signing-key-0001"; // gitleaks:allow

    private readonly string _devConnectionString = BuildIsolatedConnectionString("_esign_mock_dev");
    private readonly string _storageRoot = Path.Combine(Path.GetTempPath(), "qtkd-esign-mock-tests-" + Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await DropDatabaseIfExistsAsync(_devConnectionString);
    }

    public async Task DisposeAsync()
    {
        await DropDatabaseIfExistsAsync(_devConnectionString);
        if (Directory.Exists(_storageRoot))
        {
            try { Directory.Delete(_storageRoot, recursive: true); } catch { /* ignore best-effort cleanup */ }
        }
    }

    [Fact]
    public async Task Development_mock_webhook_builds_verifies_and_deduplicates_callbacks_using_seeded_sessions()
    {
        await using var factory = CreateAppFactory("Development", _devConnectionString, mockWebhookEnabled: true);
        using var authedClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var anonClient = factory.CreateClient();

        // 1. Kiểm tra binding cấu hình Outbox & MockWebhook từ DI và API config
        using (var scope = factory.Services.CreateScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<IOptions<OutboxOptions>>().Value;
            var webhook = scope.ServiceProvider.GetRequiredService<IOptions<EsignMockWebhookOptions>>().Value;

            Assert.Equal(4, outbox.MaxRetries);
            Assert.Equal(5, outbox.InitialRetryDelaySeconds);
            Assert.True(webhook.Enabled);
            Assert.Equal("/api/v1/esign/webhook/callback", webhook.CallbackPath);
            Assert.Equal("X-Esign-Signature", webhook.SignatureHeader);
        }

        var configResp = await authedClient.GetAsync("/api/v1/dev/esign/mock-webhook/config");
        Assert.Equal(HttpStatusCode.OK, configResp.StatusCode);
        var configJson = await configResp.Content.ReadAsStringAsync();
        Assert.Contains("\"maxRetries\":4", configJson);
        Assert.DoesNotContain(TestWebhookSigningKey, configJson); // Không bao giờ lộ SigningKey qua API

        // 2. Tạo payload + chữ ký HMAC-SHA256 hợp lệ từ Phiên ký Signing đã seed (lượt 2: Khách hàng)
        var buildResp = await authedClient.PostAsJsonAsync(
            "/api/v1/dev/esign/mock-webhook/build-payload",
            new BuildMockWebhookRequest(
                SessionId: EsignDevSeed.SigningSessionId,
                RoundOrder: 2,
                Outcome: EsignSignRoundStatuses.Signed,
                EventId: "mock-evt-task62-001"));
        Assert.Equal(HttpStatusCode.OK, buildResp.StatusCode);

        var built = await buildResp.Content.ReadFromJsonAsync<BuildMockWebhookResponse>();
        Assert.NotNull(built);
        Assert.Equal("X-Esign-Signature", built.SignatureHeader);
        Assert.Equal(EsignDevSeed.SigningSessionId, built.Payload.SessionId);
        Assert.Equal(2, built.Payload.RoundOrder);
        Assert.True(EsignWebhookSignature.VerifySignature(built.RawPayload, built.Signature, TestWebhookSigningKey));

        // 3. Gửi callback hợp lệ lần 1 -> 200 OK, Verified=true, Duplicate=false
        using (var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/dev/esign/mock-webhook/receive")
        {
            Content = new StringContent(built.RawPayload, Encoding.UTF8, "application/json"),
        })
        {
            req1.Headers.Add(built.SignatureHeader, built.Signature);
            var receiveResp1 = await anonClient.SendAsync(req1);
            Assert.Equal(HttpStatusCode.OK, receiveResp1.StatusCode);
            var body1 = await receiveResp1.Content.ReadFromJsonAsync<MockWebhookReceiveResponse>();
            Assert.NotNull(body1);
            Assert.True(body1.Verified);
            Assert.False(body1.Duplicate);
            Assert.Equal(EsignSessionStatuses.Signed, body1.SessionStatus);
        }

        // 4. Gửi lặp lại đúng EventId lần 2 -> 200 OK, Duplicate=true (chống xử lý trùng theo ADR 0015)
        using (var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/dev/esign/mock-webhook/receive")
        {
            Content = new StringContent(built.RawPayload, Encoding.UTF8, "application/json"),
        })
        {
            req2.Headers.Add(built.SignatureHeader, built.Signature);
            var receiveResp2 = await anonClient.SendAsync(req2);
            Assert.Equal(HttpStatusCode.OK, receiveResp2.StatusCode);
            var body2 = await receiveResp2.Content.ReadFromJsonAsync<MockWebhookReceiveResponse>();
            Assert.NotNull(body2);
            Assert.True(body2.Verified);
            Assert.True(body2.Duplicate);
        }

        // 5. Gửi chữ ký sai -> 401 Unauthorized
        using (var invalidSigReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/dev/esign/mock-webhook/receive")
        {
            Content = new StringContent(built.RawPayload, Encoding.UTF8, "application/json"),
        })
        {
            invalidSigReq.Headers.Add(built.SignatureHeader, "sha256=invalid");
            var invalidSigResp = await anonClient.SendAsync(invalidSigReq);
            Assert.Equal(HttpStatusCode.Unauthorized, invalidSigResp.StatusCode);
        }

        // 6. Gửi PdfHash không khớp (dù ký đúng khóa) -> 409 Conflict
        var tamperedPayload = built.Payload with { EventId = "mock-evt-task62-002", PdfHash = new string('0', 64) };
        var tamperedRaw = JsonSerializer.Serialize(tamperedPayload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var tamperedSig = EsignWebhookSignature.ComputeSignature(tamperedRaw, TestWebhookSigningKey);
        using (var mismatchReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/dev/esign/mock-webhook/receive")
        {
            Content = new StringContent(tamperedRaw, Encoding.UTF8, "application/json"),
        })
        {
            mismatchReq.Headers.Add(built.SignatureHeader, tamperedSig);
            var mismatchResp = await anonClient.SendAsync(mismatchReq);
            Assert.Equal(HttpStatusCode.Conflict, mismatchResp.StatusCode);
        }
    }

    [Fact]
    public async Task Mock_webhook_endpoints_are_disabled_outside_development_or_when_flag_is_false()
    {
        // Chuẩn bị sẵn schema tối thiểu để test Production & Development(Enabled=false)
        var migrateOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_devConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var setupDb = new AppDbContext(migrateOptions))
        {
            await setupDb.Database.MigrateAsync();
        }

        await using (var prodFactory = CreateAppFactory("Production", _devConnectionString, mockWebhookEnabled: true))
        {
            using var prodClient = prodFactory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
            var resp = await prodClient.GetAsync("/api/v1/dev/esign/mock-webhook/config");
            Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        }

        await using (var disabledDevFactory = CreateAppFactory("Development", _devConnectionString, mockWebhookEnabled: false))
        {
            using var devClient = disabledDevFactory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
            var resp = await devClient.GetAsync("/api/v1/dev/esign/mock-webhook/config");
            Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        }
    }

    [Fact]
    public async Task Signing_hashes_pdf_and_records_two_rounds_once_across_concurrent_callbacks_and_restart()
    {
        await using var factory = CreateAppFactory("Development", _devConnectionString, mockWebhookEnabled: true);
        using var owner = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var webhook = factory.CreateClient();
        var sessionId = EsignDevSeed.PendingSendSessionId;

        string expectedHash;
        ContractStatus approvalStatus;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var session = await db.Set<EsignSession>().SingleAsync(item => item.Id == sessionId);
            expectedHash = session.PdfHash;
            approvalStatus = await db.Set<Contract>().Where(item => item.Id == session.DocumentId)
                .Select(item => item.Status).SingleAsync();
            session.PdfHash = string.Empty;
            await db.SaveChangesAsync();
        }

        using var start = await owner.PostAsync($"/api/v1/dev/esign/mock-webhook/sessions/{sessionId}/start", null);
        start.EnsureSuccessStatusCode();
        var transaction = await start.Content.ReadFromJsonAsync<EsignTransaction>();
        Assert.NotNull(transaction);
        Assert.Equal(expectedHash, transaction.PdfHash);
        Assert.Equal(EsignSessionStatuses.Signing, transaction.Status);
        using var secondStart = await owner.PostAsync($"/api/v1/dev/esign/mock-webhook/sessions/{sessionId}/start", null);
        Assert.Equal(transaction, await secondStart.Content.ReadFromJsonAsync<EsignTransaction>());

        var director = await BuildCallbackAsync(owner, sessionId, 1);
        var customer = await BuildCallbackAsync(owner, sessionId, 2);
        using (var early = await DeliverCallbackAsync(webhook, customer))
        {
            Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        }

        var deliveries = await Task.WhenAll(
            DeliverCallbackAsync(webhook, director),
            DeliverCallbackAsync(webhook, director));
        var results = new List<MockWebhookReceiveResponse>();
        foreach (var delivery in deliveries)
        {
            using var response = delivery;
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<MockWebhookReceiveResponse>();
            Assert.NotNull(result);
            Assert.Equal(EsignSessionStatuses.Signing, result.SessionStatus);
            results.Add(result);
        }
        Assert.Single(results, result => !result.Duplicate);

        using (var delivery = await DeliverCallbackAsync(webhook, customer))
        {
            delivery.EnsureSuccessStatusCode();
            var result = await delivery.Content.ReadFromJsonAsync<MockWebhookReceiveResponse>();
            Assert.NotNull(result);
            Assert.False(result.Duplicate);
            Assert.Equal(EsignSessionStatuses.Signed, result.SessionStatus);
        }

        await using var restarted = CreateAppFactory("Development", _devConnectionString, mockWebhookEnabled: true);
        using var restartedWebhook = restarted.CreateClient();
        using var replay = await DeliverCallbackAsync(restartedWebhook, director);
        replay.EnsureSuccessStatusCode();
        var afterRestart = await replay.Content.ReadFromJsonAsync<MockWebhookReceiveResponse>();
        Assert.NotNull(afterRestart);
        Assert.True(afterRestart.Duplicate);
        Assert.Equal(EsignSessionStatuses.Signed, afterRestart.SessionStatus);

        await using var verificationScope = restarted.Services.CreateAsyncScope();
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var persisted = await verificationDb.Set<EsignSession>().SingleAsync(item => item.Id == sessionId);
        var rounds = JsonSerializer.Deserialize<EsignSignRoundItem[]>(persisted.SignRounds,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(rounds);
        Assert.Collection(rounds,
            round =>
            {
                Assert.Equal(EsignSignRoundStatuses.Signed, round.Status);
                Assert.Equal(director.Payload.EventId, round.CallbackEventId);
                Assert.Equal(director.Payload.OccurredAtUtc, round.SignedAt);
            },
            round =>
            {
                Assert.Equal(EsignSignRoundStatuses.Signed, round.Status);
                Assert.Equal(customer.Payload.EventId, round.CallbackEventId);
                Assert.Equal(customer.Payload.OccurredAtUtc, round.SignedAt);
            });
        Assert.Equal(expectedHash, persisted.PdfHash);
        Assert.Equal(2, await verificationDb.Set<SystemAuditLog>().CountAsync(log =>
            log.EntityId == sessionId && log.Action == "ApplyElectronicSigningCallback"));
        Assert.Equal(3, await verificationDb.Set<OutboxEvent>().CountAsync(item =>
            item.RelatedEntityId == sessionId && item.EventType == EsignOutboxEventTypes.SendNotification));
        Assert.Equal(approvalStatus, await verificationDb.Set<Contract>().Where(item => item.Id == persisted.DocumentId)
            .Select(item => item.Status).SingleAsync());
    }

    [Fact]
    public async Task Signing_uses_injected_provider_and_preserves_pending_session_after_transient_error()
    {
        var provider = new FailingOnceProvider();
        await using var factory = CreateAppFactory("Development", _devConnectionString, mockWebhookEnabled: true)
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEsignProvider>();
                services.AddSingleton<IEsignProvider>(provider);
            }));
        var sessionId = EsignDevSeed.PendingSendSessionId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var signing = scope.ServiceProvider.GetRequiredService<EsignService>();
            await Assert.ThrowsAsync<HttpRequestException>(() => signing.StartAsync(sessionId, CancellationToken.None));

            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var pending = await db.Set<EsignSession>().AsNoTracking().SingleAsync(item => item.Id == sessionId);
            Assert.Equal(EsignSessionStatuses.PendingSend, pending.Status);
            Assert.Null(pending.ExternalTransactionId);
        }

        await using var retry = factory.Services.CreateAsyncScope();
        var transaction = await retry.ServiceProvider.GetRequiredService<EsignService>()
            .StartAsync(sessionId, CancellationToken.None);
        Assert.Equal("alternate-provider-transaction", transaction.ExternalTransactionId);
        Assert.Equal(EsignSessionStatuses.Signing, transaction.Status);
        Assert.Equal([sessionId, sessionId], provider.Attempts);
        Assert.All(provider.Hashes, hash => Assert.Equal(transaction.PdfHash, hash));
    }

    [Theory]
    [InlineData(EsignSignRoundStatuses.Failed, EsignSessionStatuses.Failed)]
    [InlineData(EsignCallback.Expired, EsignSessionStatuses.Failed)]
    [InlineData(EsignSignRoundStatuses.Declined, EsignSessionStatuses.Cancelled)]
    public async Task Signing_records_terminal_outcomes_without_recording_a_signature(string outcome, string status)
    {
        await using var factory = CreateAppFactory("Development", _devConnectionString, mockWebhookEnabled: true);
        using var owner = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var webhook = factory.CreateClient();
        var sessionId = EsignDevSeed.SigningSessionId;
        var callback = await BuildCallbackAsync(owner, sessionId, 2, outcome);
        using var delivery = await DeliverCallbackAsync(webhook, callback);
        delivery.EnsureSuccessStatusCode();
        var result = await delivery.Content.ReadFromJsonAsync<MockWebhookReceiveResponse>();
        Assert.NotNull(result);
        Assert.Equal(status, result.SessionStatus);

        var late = await BuildCallbackAsync(owner, sessionId, 2);
        using var replay = await DeliverCallbackAsync(webhook, late);
        var ignored = await replay.Content.ReadFromJsonAsync<MockWebhookReceiveResponse>();
        Assert.NotNull(ignored);
        Assert.True(ignored.Duplicate);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var session = await db.Set<EsignSession>().SingleAsync(item => item.Id == sessionId);
        Assert.Equal(status, session.Status);
        Assert.Equal("Kết quả kiểm thử.", session.FailureReason);
        var rounds = JsonSerializer.Deserialize<EsignSignRoundItem[]>(session.SignRounds,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(rounds);
        Assert.Null(rounds.Single(round => round.Order == 2).SignedAt);
        Assert.Equal(1, await db.Set<SystemAuditLog>().CountAsync(log =>
            log.EntityId == sessionId && log.Action == "ApplyElectronicSigningCallback"));
    }

    [Theory]
    [InlineData(30, HttpStatusCode.OK)]
    [InlineData(300, HttpStatusCode.OK)]
    [InlineData(301, HttpStatusCode.Conflict)]
    public async Task Canonical_webhook_accepts_clock_skew_within_five_minutes(int secondsBeforeCreation, HttpStatusCode expected)
    {
        await using var factory = CreateAppFactory("Development", _devConnectionString, mockWebhookEnabled: true);
        using var owner = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var webhook = factory.CreateClient();
        var sessionId = EsignDevSeed.PendingSendSessionId;
        using var start = await owner.PostAsync($"/api/v1/dev/esign/mock-webhook/sessions/{sessionId}/start", null);
        start.EnsureSuccessStatusCode();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var createdAt = await db.Set<EsignSession>().Where(session => session.Id == sessionId)
            .Select(session => session.CreatedAt).SingleAsync();
        var built = await BuildCallbackAsync(owner, sessionId, 1);
        var payload = built.Payload with { OccurredAtUtc = createdAt.AddSeconds(-secondsBeforeCreation) };
        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var callback = built with
        {
            Payload = payload,
            RawPayload = json,
            Signature = EsignWebhookSignature.ComputeSignature(json, TestWebhookSigningKey),
        };
        using var response = await DeliverCallbackAsync(webhook, callback);
        Assert.Equal(expected, response.StatusCode);

        if (expected == HttpStatusCode.OK)
        {
            var result = await response.Content.ReadFromJsonAsync<EsignWebhookResponse>();
            Assert.NotNull(result);
            Assert.False(result.Duplicate);
            var session = await db.Set<EsignSession>().SingleAsync(item => item.Id == sessionId);
            var rounds = JsonSerializer.Deserialize<EsignSignRoundItem[]>(session.SignRounds,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.NotNull(rounds);
            Assert.Equal(payload.OccurredAtUtc, rounds.Single(round => round.Order == 1).SignedAt);
        }
        else
        {
            using var jsonError = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("esign.webhook.invalid_timestamp", jsonError.RootElement.GetProperty("code").GetString());
        }
    }

    private static async Task<BuildMockWebhookResponse> BuildCallbackAsync(HttpClient owner, Guid sessionId, int round,
        string outcome = EsignSignRoundStatuses.Signed)
    {
        using var response = await owner.PostAsJsonAsync("/api/v1/dev/esign/mock-webhook/build-payload",
            new BuildMockWebhookRequest(sessionId, round, outcome, "Kết quả kiểm thử."));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BuildMockWebhookResponse>())!;
    }

    private static async Task<HttpResponseMessage> DeliverCallbackAsync(HttpClient client, BuildMockWebhookResponse callback)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, callback.CallbackPath)
        {
            Content = new StringContent(callback.RawPayload, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(callback.SignatureHeader, callback.Signature);
        return await client.SendAsync(request);
    }

    private sealed class FailingOnceProvider : IEsignProvider
    {
        public bool Enabled => true;

        public List<Guid> Attempts { get; } = [];

        public List<string> Hashes { get; } = [];

        public async Task<string> CreateTransactionAsync(EsignTransactionRequest request, CancellationToken cancellationToken)
        {
            Attempts.Add(request.SessionId);
            Hashes.Add(request.PdfHash);
            var hash = await global::System.Security.Cryptography.SHA256.HashDataAsync(request.Pdf, cancellationToken);
            Assert.Equal(request.PdfHash, Convert.ToHexStringLower(hash));
            Assert.Equal(2, request.Rounds.Count);

            if (Attempts.Count == 1)
            {
                throw new HttpRequestException("Temporary provider failure.");
            }
            return "alternate-provider-transaction";
        }

        public Task CancelTransactionAsync(EsignCancelTransactionRequest request, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public EsignCallback ReadCallback(byte[] body, IHeaderDictionary headers) => throw new NotSupportedException();
    }

    private WebApplicationFactory<Program> CreateAppFactory(
        string environmentName,
        string connectionString,
        bool mockWebhookEnabled) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environmentName);
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("Jwt:Key", TestAuth.JwtKey);
            builder.UseSetting("Storage:RootPath", _storageRoot);
            builder.UseSetting("Pricing:ActivationJobEnabled", "false");
            builder.UseSetting("Contracts:LifecycleJobEnabled", "false");
            builder.UseSetting("Outbox:WorkerEnabled", "false");
            builder.UseSetting("Outbox:MaxRetries", "4");
            builder.UseSetting("Outbox:InitialRetryDelaySeconds", "5");
            builder.UseSetting("Esign:MockWebhook:Enabled", mockWebhookEnabled.ToString());
            builder.UseSetting("Esign:MockWebhook:SigningKey", TestWebhookSigningKey);
        });

    private static string BuildIsolatedConnectionString(string suffix)
    {
        DotNetEnv.Env.NoClobber().TraversePath().Load();
        var baseConnection = Environment.GetEnvironmentVariable("ConnectionStrings__Test")
            ?? throw new InvalidOperationException("Thiếu biến môi trường ConnectionStrings__Test.");
        var csb = new NpgsqlConnectionStringBuilder(baseConnection);
        csb.Database = (csb.Database ?? "qtkd_test") + suffix;
        return csb.ConnectionString;
    }

    private static async Task DropDatabaseIfExistsAsync(string connectionString)
    {
        await using (var poolConn = new NpgsqlConnection(connectionString))
        {
            NpgsqlConnection.ClearPool(poolConn);
        }

        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options;
        await using var db = new AppDbContext(options);
        try
        {
            await db.Database.EnsureDeletedAsync();
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
        }
    }
}
