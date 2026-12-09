using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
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
            Assert.Equal(EsignSessionStatuses.Signing, body1.SessionStatus);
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
