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
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Signing;

[Collection(ApiCollection.Name)]
public sealed class SigningOutboxWorkerTests : IAsyncLifetime
{
    private const string TestWebhookSigningKey = "test-only-esign-worker-signing-key-0001"; // gitleaks:allow
    private static readonly byte[] MinimalPdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");

    private readonly string _connectionString = BuildIsolatedConnectionString("_esign_outbox_worker");
    private readonly string _storageRoot = Path.Combine(Path.GetTempPath(), "qtkd-esign-worker-tests-" + Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await DropDatabaseIfExistsAsync(_connectionString);
    }

    public async Task DisposeAsync()
    {
        await DropDatabaseIfExistsAsync(_connectionString);
        if (Directory.Exists(_storageRoot))
        {
            try { Directory.Delete(_storageRoot, recursive: true); } catch { /* ignore best-effort cleanup */ }
        }
    }

    [Fact]
    public async Task Enqueue_session_persists_session_audit_and_outbox_in_same_transaction_and_deduplicates_idempotency_key()
    {
        await using var factory = CreateFactory();
        var seeded = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);

        Guid sessionId;
        Guid? outboxId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var req = new EnqueueEsignSessionRequest(
                DocumentType: ApprovalSeed.ContractDocumentType,
                DocumentId: seeded.ContractId,
                PdfFilePath: seeded.PdfPath,
                Rounds: BuildTwoRounds(seeded.CustomerEmail),
                CreatedBy: IdentitySeed.Users.MinhAnh.Id,
                IdempotencyKey: "enqueue-key-1");

            var first = await esign.EnqueueSessionAsync(req, CancellationToken.None);
            Assert.False(first.Deduplicated);
            Assert.NotNull(first.OutboxEventId);
            Assert.Equal(EsignSessionStatuses.PendingSend, first.Session.Status);
            Assert.Equal(64, first.Session.PdfHash.Length);
            Assert.Equal(0, first.Session.RetryCount);
            sessionId = first.Session.Id;
            outboxId = first.OutboxEventId;

            var audit = await db.Set<SystemAuditLog>().AsNoTracking()
                .SingleAsync(l => l.EntityId == sessionId && l.Action == "QueueElectronicSigning");
            Assert.Equal(IdentitySeed.Users.MinhAnh.Id, audit.UserId);
            Assert.Equal(EsignSessionStatuses.PendingSend, audit.StatusAfter);

            var outbox = await db.Set<OutboxEvent>().AsNoTracking().SingleAsync(o => o.Id == outboxId.Value);
            Assert.Equal(EsignOutboxEventTypes.CreateTransaction, outbox.EventType);
            Assert.Equal(OutboxEventStatuses.Pending, outbox.Status);
            Assert.Equal(sessionId, outbox.RelatedEntityId);

            var contractStatus = await db.Set<Contract>().AsNoTracking()
                .Where(c => c.Id == seeded.ContractId)
                .Select(c => c.Status)
                .SingleAsync();
            Assert.Equal(ContractStatus.Approved, contractStatus);

            var duplicate = await esign.EnqueueSessionAsync(req, CancellationToken.None);
            Assert.True(duplicate.Deduplicated);
            Assert.Equal(sessionId, duplicate.Session.Id);
            Assert.Equal(1, await db.Set<OutboxEvent>().CountAsync(o =>
                o.RelatedEntityId == sessionId && o.EventType == EsignOutboxEventTypes.CreateTransaction));

            var conflict = await Assert.ThrowsAsync<EsignException>(() =>
                esign.EnqueueSessionAsync(req with { IdempotencyKey = "enqueue-key-2" }, CancellationToken.None));
            Assert.Equal(EsignError.Conflict, conflict.Error);
            Assert.Equal("esign.webhook.active_exists", conflict.Code);
        }

        // Concurrent enqueue with the same idempotency key handles PostgreSQL 23505 cleanly.
        var concurrentSeed = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
        var concurrentReq = new EnqueueEsignSessionRequest(
            DocumentType: ApprovalSeed.ContractDocumentType,
            DocumentId: concurrentSeed.ContractId,
            PdfFilePath: concurrentSeed.PdfPath,
            Rounds: BuildTwoRounds(concurrentSeed.CustomerEmail),
            CreatedBy: IdentitySeed.Users.MinhAnh.Id,
            IdempotencyKey: "concurrent-key-1");

        var concurrentResults = await Task.WhenAll(
            EnqueueInNewScopeAsync(factory, concurrentReq),
            EnqueueInNewScopeAsync(factory, concurrentReq));

        Assert.Equal(concurrentResults[0].Session.Id, concurrentResults[1].Session.Id);
        Assert.Single(concurrentResults, r => !r.Deduplicated);
        Assert.Single(concurrentResults, r => r.Deduplicated);
    }

    [Fact]
    public async Task Dispatch_status_endpoint_returns_clear_status_retry_and_error_details_and_enforces_access()
    {
        await using var factory = CreateFactory();
        var seeded = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);

        Guid sessionId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            var enqueued = await esign.EnqueueSessionAsync(
                new EnqueueEsignSessionRequest(
                    ApprovalSeed.ContractDocumentType,
                    seeded.ContractId,
                    seeded.PdfPath,
                    BuildTwoRounds(seeded.CustomerEmail),
                    IdentitySeed.Users.MinhAnh.Id,
                    "dispatch-status-key-1"),
                CancellationToken.None);
            sessionId = enqueued.Session.Id;
        }

        using var ownerClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var okResponse = await ownerClient.GetAsync($"/api/v1/esign/sessions/{sessionId}/dispatch-status");
        Assert.Equal(HttpStatusCode.OK, okResponse.StatusCode);

        var status = await okResponse.Content.ReadFromJsonAsync<EsignSessionDispatchStatus>();
        Assert.NotNull(status);
        Assert.Equal(sessionId, status.SessionId);
        Assert.Equal(EsignSessionStatuses.PendingSend, status.Status);
        Assert.Equal("Chờ gửi ký", status.StatusLabel);
        Assert.Equal(0, status.RetryCount);
        Assert.Equal(3, status.MaxRetries);
        Assert.Single(status.OutboxEvents);

        using var otherSalesClient = factory.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        var forbiddenResponse = await otherSalesClient.GetAsync($"/api/v1/esign/sessions/{sessionId}/dispatch-status");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);
    }

    private static async Task<EnqueueEsignSessionResult> EnqueueInNewScopeAsync(
        WebApplicationFactory<Program> factory,
        EnqueueEsignSessionRequest request)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
        return await esign.EnqueueSessionAsync(request, CancellationToken.None);
    }

    private static IReadOnlyList<EsignSignRoundItem> BuildTwoRounds(string customerEmail) =>
    [
        new(1, EsignSignerParties.Director, IdentitySeed.Users.DucHung.FullName, IdentitySeed.Users.DucHung.Email, IdentitySeed.Users.DucHung.Id, EsignSignRoundStatuses.Pending, null),
        new(2, EsignSignerParties.Customer, "Đại diện Khách hàng", customerEmail, null, EsignSignRoundStatuses.Pending, null),
    ];

    private async Task<(Guid ContractId, string PdfPath, string CustomerEmail)> SeedApprovedContractWithPdfAsync(
        WebApplicationFactory<Program> factory,
        Guid ownerUserId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var customerId = Guid.NewGuid();
        var customerEmail = $"signer-{suffix}@example.com";
        var docTypeId = await db.Set<DocumentType>()
            .Where(d => d.Code == ApprovalSeed.ContractDocumentType)
            .Select(d => d.Id)
            .FirstAsync();

        db.Set<Customer>().Add(new Customer
        {
            Id = customerId,
            Code = $"KH-{suffix}",
            Name = $"Khách hàng {suffix}",
            TaxCode = "0312345678",
            Address = "TP.HCM",
            Representative = "Nguyễn Văn A",
            ContactPerson = "Nguyễn Văn A",
            Phone = "0901234567",
            Email = customerEmail,
            Status = CustomerStatus.Active,
            CreatedBy = ownerUserId,
        });

        await using var ms = new MemoryStream(MinimalPdfBytes);
        IFormFile file = new FormFile(ms, 0, MinimalPdfBytes.Length, "file", $"contract-{suffix}.pdf")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf",
        };
        var stored = await storage.SaveAsync(Guid.NewGuid(), file, CancellationToken.None);

        var contractId = Guid.NewGuid();
        db.Set<Contract>().Add(new Contract
        {
            Id = contractId,
            Code = $"HD-{suffix}",
            CustomerId = customerId,
            DocumentTypeId = docTypeId,
            Name = $"Hợp đồng {suffix}",
            Status = ContractStatus.Approved,
            CreatedBy = ownerUserId,
            EffectiveDate = DateTimeOffset.UtcNow.AddDays(1),
            ExpiryDate = DateTimeOffset.UtcNow.AddYears(1),
        });

        await db.SaveChangesAsync();
        return (contractId, stored.StoragePath, customerEmail);
    }

    private WebApplicationFactory<Program> CreateFactory(
        Action<IServiceCollection>? configureServices = null,
        Dictionary<string, string?>? extraSettings = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Default", _connectionString);
            builder.UseSetting("Jwt:Key", TestAuth.JwtKey);
            builder.UseSetting("Storage:RootPath", _storageRoot);
            builder.UseSetting("Pricing:ActivationJobEnabled", "false");
            builder.UseSetting("Contracts:LifecycleJobEnabled", "false");
            builder.UseSetting(DevBusinessSeedRunner.EnabledConfigKey, "false");
            builder.UseSetting("Outbox:WorkerEnabled", "false");
            builder.UseSetting("Outbox:MaxRetries", "3");
            builder.UseSetting("Outbox:InitialRetryDelaySeconds", "5");
            builder.UseSetting("Outbox:BackoffMultiplier", "2.0");
            builder.UseSetting("Outbox:MaxRetryDelaySeconds", "60");
            builder.UseSetting("Outbox:LeaseDurationSeconds", "60");
            builder.UseSetting("Esign:MockWebhook:Enabled", "true");
            builder.UseSetting("Esign:MockWebhook:SigningKey", TestWebhookSigningKey);

            if (extraSettings is not null)
            {
                foreach (var (key, value) in extraSettings)
                {
                    builder.UseSetting(key, value);
                }
            }

            if (configureServices is not null)
            {
                builder.ConfigureServices(configureServices);
            }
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

    internal sealed class ManualTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtc.ToUniversalTime();

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);

        public void SetUtcNow(DateTimeOffset value) => _utcNow = value.ToUniversalTime();
    }
}
