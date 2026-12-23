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
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Signing;

[Collection(ApiCollection.Name)]
public sealed class SigningOutboxWorkerTests : IAsyncLifetime
{
    private const string TestWebhookSigningKey = "test-only-esign-worker-signing-key-0001"; // gitleaks:allow
    private static readonly byte[] MinimalPdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");
    private static int _taxCodeSequence;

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

        using var anonClient = factory.CreateClient();
        var unauthorizedResponse = await anonClient.GetAsync($"/api/v1/esign/sessions/{sessionId}/dispatch-status");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorizedResponse.StatusCode);

        using var ownerClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var notFoundResponse = await ownerClient.GetAsync($"/api/v1/esign/sessions/{Guid.NewGuid()}/dispatch-status");
        Assert.Equal(HttpStatusCode.NotFound, notFoundResponse.StatusCode);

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

        using var managerClient = factory.CreateClientAs(IdentitySeed.Users.ThuHa.Id);
        var managerOk = await managerClient.GetAsync($"/api/v1/esign/sessions/{sessionId}/dispatch-status");
        Assert.Equal(HttpStatusCode.OK, managerOk.StatusCode);

        using var adminClient = factory.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var adminOk = await adminClient.GetAsync($"/api/v1/esign/sessions/{sessionId}/dispatch-status");
        Assert.Equal(HttpStatusCode.OK, adminOk.StatusCode);

        using var otherSalesClient = factory.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        var forbiddenResponse = await otherSalesClient.GetAsync($"/api/v1/esign/sessions/{sessionId}/dispatch-status");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);

        // Contract.ViewAll must NOT grant read access to PaymentSheet signing dispatch status;
        // real PaymentSheet exercises PaymentSheetSigningDocumentHandler.CanView.
        Guid paymentSessionId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var customerId = await db.Set<Contract>()
                .Where(c => c.Id == seeded.ContractId)
                .Select(c => c.CustomerId)
                .SingleAsync();
            var now = DateTimeOffset.UtcNow;
            var periodId = Guid.NewGuid();
            var paymentSheetId = Guid.NewGuid();
            db.Set<ProductionPeriod>().Add(new ProductionPeriod
            {
                Id = periodId,
                ContractId = seeded.ContractId,
                PeriodName = "Tháng 12/2026",
                PeriodStart = now.AddDays(-30),
                PeriodEnd = now,
                CreatedAt = now,
            });
            db.Set<PaymentSheet>().Add(new PaymentSheet
            {
                Id = paymentSheetId,
                Code = $"TT-2026-{Guid.NewGuid().ToString("N")[..6]}",
                CustomerId = customerId,
                ContractId = seeded.ContractId,
                PeriodId = periodId,
                DocumentTypeId = DocumentTypeSeed.PaymentSheet.Id,
                Status = PaymentSheetSigningDocumentHandler.ApprovedStatus,
                CreatedBy = IdentitySeed.Users.ThuHuong.Id,
                CreatedAt = now,
            });
            await db.SaveChangesAsync();

            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            var enqueuedPayment = await esign.EnqueueSessionAsync(
                new EnqueueEsignSessionRequest(
                    PaymentSheetSigningDocumentHandler.DocumentTypeCode,
                    paymentSheetId,
                    seeded.PdfPath,
                    BuildTwoRounds(seeded.CustomerEmail),
                    IdentitySeed.Users.ThuHuong.Id,
                    "dispatch-status-payment-1"),
                CancellationToken.None);
            paymentSessionId = enqueuedPayment.Session.Id;
        }

        var paymentForbidden = await managerClient.GetAsync($"/api/v1/esign/sessions/{paymentSessionId}/dispatch-status");
        Assert.Equal(HttpStatusCode.Forbidden, paymentForbidden.StatusCode);

        using var accountingManagerClient = factory.CreateClientAs(IdentitySeed.Users.BaoNgoc.Id);
        var paymentAccountingOk = await accountingManagerClient.GetAsync($"/api/v1/esign/sessions/{paymentSessionId}/dispatch-status");
        Assert.Equal(HttpStatusCode.OK, paymentAccountingOk.StatusCode);

        var paymentAdminOk = await adminClient.GetAsync($"/api/v1/esign/sessions/{paymentSessionId}/dispatch-status");
        Assert.Equal(HttpStatusCode.OK, paymentAdminOk.StatusCode);
    }

    [Fact]
    public async Task Notification_dispatcher_creates_notifications_once_per_event_and_recipient()
    {
        await using var factory = CreateFactory();
        var seeded = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<ISigningNotificationDispatcher>();
        var esign = scope.ServiceProvider.GetRequiredService<EsignService>();

        var customerAccountId = Guid.NewGuid();
        db.Set<CustomerAccount>().Add(new CustomerAccount
        {
            Id = customerAccountId,
            Email = seeded.CustomerEmail,
            CompanyName = "Khách hàng Test",
            TaxCode = "0312345678",
            ContactName = "Người đại diện",
            PasswordHash = IdentitySeed.DefaultPasswordHash,
            Status = CustomerAccountStatuses.Active,
        });
        await db.SaveChangesAsync();

        var enqueued = await esign.EnqueueSessionAsync(
            new EnqueueEsignSessionRequest(
                ApprovalSeed.ContractDocumentType,
                seeded.ContractId,
                seeded.PdfPath,
                BuildTwoRounds(seeded.CustomerEmail),
                IdentitySeed.Users.MinhAnh.Id,
                "notify-test-key-1"),
            CancellationToken.None);

        var directorEvent = new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = EsignOutboxEventTypes.SendNotification,
            RelatedEntityType = nameof(EsignSession),
            RelatedEntityId = enqueued.Session.Id,
            Payload = JsonSerializer.Serialize(new
            {
                sessionId = enqueued.Session.Id,
                purpose = "SigningRequested",
                roundOrder = 1,
                status = EsignSessionStatuses.Signing,
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
        };

        var customerEvent = new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = EsignOutboxEventTypes.SendNotification,
            RelatedEntityType = nameof(EsignSession),
            RelatedEntityId = enqueued.Session.Id,
            Payload = JsonSerializer.Serialize(new
            {
                sessionId = enqueued.Session.Id,
                purpose = "SigningRequested",
                roundOrder = 2,
                status = EsignSessionStatuses.Signing,
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
        };

        var failedEvent = new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = EsignOutboxEventTypes.SendNotification,
            RelatedEntityType = nameof(EsignSession),
            RelatedEntityId = enqueued.Session.Id,
            Payload = JsonSerializer.Serialize(new
            {
                sessionId = enqueued.Session.Id,
                purpose = "SigningDispatchFailed",
                status = EsignSessionStatuses.Failed,
                recipientUserId = IdentitySeed.Users.MinhAnh.Id,
                reason = "Dịch vụ ký không phản hồi sau 3 lần thử lại.",
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
        };

        // Dispatch twice to simulate outbox redelivery.
        await dispatcher.DispatchAsync(directorEvent, CancellationToken.None);
        await dispatcher.DispatchAsync(directorEvent, CancellationToken.None);
        await dispatcher.DispatchAsync(customerEvent, CancellationToken.None);
        await dispatcher.DispatchAsync(customerEvent, CancellationToken.None);
        await dispatcher.DispatchAsync(failedEvent, CancellationToken.None);
        await dispatcher.DispatchAsync(failedEvent, CancellationToken.None);
        await db.SaveChangesAsync();

        var notifications = await db.Set<Notification>().AsNoTracking()
            .Where(n => n.RelatedEntityId == enqueued.Session.Id)
            .ToListAsync();
        Assert.Equal(3, notifications.Count);

        Assert.Single(notifications, n => n.RecipientUserId == IdentitySeed.Users.DucHung.Id && n.NotificationType == "SigningRequested");
        Assert.Single(notifications, n => n.RecipientCustomerAccountId == customerAccountId && n.NotificationType == "SigningRequested");
        var failureNote = Assert.Single(notifications, n => n.RecipientUserId == IdentitySeed.Users.MinhAnh.Id && n.NotificationType == "SigningDispatchFailed");
        Assert.Contains("3 lần thử lại", failureNote.Message);
        Assert.DoesNotContain("APR-07", failureNote.Message);
        Assert.DoesNotContain("UC-16", failureNote.Title);

        // Missing CustomerAccount skips cleanly without throwing.
        var unknownCustomerSession = await esign.EnqueueSessionAsync(
            new EnqueueEsignSessionRequest(
                ApprovalSeed.ContractDocumentType,
                (await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id)).ContractId,
                seeded.PdfPath,
                BuildTwoRounds("no-portal-account@example.com"),
                IdentitySeed.Users.MinhAnh.Id,
                "notify-missing-account-key-1"),
            CancellationToken.None);
        var missingCustomerEvent = new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = EsignOutboxEventTypes.SendNotification,
            RelatedEntityType = nameof(EsignSession),
            RelatedEntityId = unknownCustomerSession.Session.Id,
            Payload = JsonSerializer.Serialize(new
            {
                sessionId = unknownCustomerSession.Session.Id,
                purpose = "SigningRequested",
                roundOrder = 2,
                status = EsignSessionStatuses.Signing,
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
        };
        await dispatcher.DispatchAsync(missingCustomerEvent, CancellationToken.None);
        await db.SaveChangesAsync();
        Assert.Equal(0, await db.Set<Notification>().CountAsync(n => n.RelatedEntityId == unknownCustomerSession.Session.Id));
    }

    [Fact]
    public async Task Processor_retries_with_exponential_backoff_and_succeeds_without_changing_approved_contract()
    {
        var t0 = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(t0);
        var provider = new ScriptedEsignProvider(createBehavior: (_, attempt) =>
            attempt <= 2 ? throw new HttpRequestException($"Transient outage #{attempt}") : $"TX-OK-{attempt}");

        await using var factory = CreateFactory(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.RemoveAll<IEsignProvider>();
            services.AddSingleton<IEsignProvider>(provider);
        });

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
                    "backoff-key-1"),
                CancellationToken.None);
            sessionId = enqueued.Session.Id;
        }

        // Attempt 1 at t0 fails -> NextAttemptAt = t0 + 5s
        var batch1 = await ProcessBatchAsync(factory);
        Assert.Equal(new SigningOutboxBatchResult(Claimed: 1, Succeeded: 0, Rescheduled: 1, Failed: 0, SkippedStale: 0), batch1);
        await AssertSessionAndContractAsync(factory, sessionId, seeded.ContractId, EsignSessionStatuses.PendingSend, 1, t0.AddSeconds(5));

        // Poll at t0 + 4s respects backoff
        clock.Advance(TimeSpan.FromSeconds(4));
        var tooEarly = await ProcessBatchAsync(factory);
        Assert.Equal(0, tooEarly.Claimed);

        // Attempt 2 at t0 + 5s fails -> NextAttemptAt = t0 + 5s + 10s
        clock.Advance(TimeSpan.FromSeconds(1));
        var batch2 = await ProcessBatchAsync(factory);
        Assert.Equal(new SigningOutboxBatchResult(Claimed: 1, Succeeded: 0, Rescheduled: 1, Failed: 0, SkippedStale: 0), batch2);
        await AssertSessionAndContractAsync(factory, sessionId, seeded.ContractId, EsignSessionStatuses.PendingSend, 2, t0.AddSeconds(15));

        // Attempt 3 at t0 + 15s succeeds
        clock.Advance(TimeSpan.FromSeconds(10));
        var batch3 = await ProcessBatchAsync(factory);
        Assert.Equal(new SigningOutboxBatchResult(Claimed: 1, Succeeded: 1, Rescheduled: 0, Failed: 0, SkippedStale: 0), batch3);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var session = await db.Set<EsignSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId);
            Assert.Equal(EsignSessionStatuses.Signing, session.Status);
            Assert.Null(session.FailureReason);
            Assert.Equal("TX-OK-3", session.ExternalTransactionId);

            var createEvt = await db.Set<OutboxEvent>().AsNoTracking()
                .SingleAsync(o => o.RelatedEntityId == sessionId && o.EventType == EsignOutboxEventTypes.CreateTransaction);
            Assert.Equal(OutboxEventStatuses.Processed, createEvt.Status);
            Assert.NotNull(createEvt.ProcessedAt);

            Assert.True(await db.Set<OutboxEvent>().AnyAsync(o =>
                o.RelatedEntityId == sessionId && o.EventType == EsignOutboxEventTypes.SendNotification));
            Assert.Equal(ContractStatus.Approved, await db.Set<Contract>()
                .Where(c => c.Id == seeded.ContractId).Select(c => c.Status).SingleAsync());
        }

        Assert.Equal([sessionId, sessionId, sessionId], provider.CreateAttempts);
    }

    [Fact]
    public async Task Processor_marks_session_failed_with_clear_reason_and_notifies_owner_when_retries_exhausted()
    {
        var t0 = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(t0);
        var provider = new ScriptedEsignProvider(createBehavior: (_, _) => throw new TimeoutException("E-Sign timeout"));

        await using var factory = CreateFactory(
            configureServices: services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.RemoveAll<IEsignProvider>();
                services.AddSingleton<IEsignProvider>(provider);
            },
            extraSettings: new() { ["Outbox:MaxRetries"] = "2" });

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
                    "exhaust-key-1"),
                CancellationToken.None);
            sessionId = enqueued.Session.Id;
        }

        // Initial attempt + 2 retries
        Assert.Equal(1, (await ProcessBatchAsync(factory)).Rescheduled);
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1, (await ProcessBatchAsync(factory)).Rescheduled);
        clock.Advance(TimeSpan.FromSeconds(10));
        var finalBatch = await ProcessBatchAsync(factory);
        Assert.Equal(1, finalBatch.Failed);

        // Process the emitted SigningDispatchFailed notification outbox event
        var notifyBatch = await ProcessBatchAsync(factory);
        Assert.Equal(1, notifyBatch.Succeeded);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var session = await db.Set<EsignSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId);
            Assert.Equal(EsignSessionStatuses.Failed, session.Status);
            Assert.Equal(2, session.RetryCount);
            Assert.NotNull(session.FailureReason);
            Assert.Contains("2 lần thử lại", session.FailureReason);
            Assert.Contains("Dịch vụ ký điện tử quá thời gian phản hồi.", session.FailureReason);
            Assert.DoesNotContain("E-Sign timeout", session.FailureReason);

            var createEvt = await db.Set<OutboxEvent>().AsNoTracking()
                .SingleAsync(o => o.RelatedEntityId == sessionId && o.EventType == EsignOutboxEventTypes.CreateTransaction);
            Assert.Equal(OutboxEventStatuses.Failed, createEvt.Status);
            Assert.NotNull(createEvt.ProcessedAt);
            Assert.Contains("Dịch vụ ký điện tử quá thời gian phản hồi.", createEvt.LastError);
            Assert.DoesNotContain("E-Sign timeout", createEvt.LastError);

            Assert.True(await db.Set<SystemAuditLog>().AnyAsync(l =>
                l.EntityId == sessionId && l.Action == "FailElectronicSigningDispatch"
                && l.StatusBefore == EsignSessionStatuses.PendingSend && l.StatusAfter == EsignSessionStatuses.Failed));

            var notification = await db.Set<Notification>().AsNoTracking()
                .SingleAsync(n => n.RelatedEntityId == sessionId && n.NotificationType == "SigningDispatchFailed");
            Assert.Equal(IdentitySeed.Users.MinhAnh.Id, notification.RecipientUserId);
            Assert.Contains("Dịch vụ ký điện tử quá thời gian phản hồi.", notification.Message);
            Assert.DoesNotContain("E-Sign timeout", notification.Message);

            Assert.Equal(ContractStatus.Approved, await db.Set<Contract>()
                .Where(c => c.Id == seeded.ContractId).Select(c => c.Status).SingleAsync());
        }

        using var ownerClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var status = await ownerClient.GetFromJsonAsync<EsignSessionDispatchStatus>(
            $"/api/v1/esign/sessions/{sessionId}/dispatch-status");
        Assert.NotNull(status);
        Assert.Equal(EsignSessionStatuses.Failed, status.Status);
        Assert.Equal(2, status.RetryCount);
        Assert.Equal(2, status.MaxRetries);
        Assert.Contains("Dịch vụ ký điện tử quá thời gian phản hồi.", status.FailureReason);
        Assert.DoesNotContain("E-Sign timeout", status.FailureReason);
    }

    [Fact]
    public async Task Processor_reclaims_expired_processing_lease_after_simulated_worker_crash()
    {
        var t0 = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(t0);
        var provider = new ScriptedEsignProvider(createBehavior: (_, _) => "TX-RECLAIMED");

        await using var factory = CreateFactory(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.RemoveAll<IEsignProvider>();
            services.AddSingleton<IEsignProvider>(provider);
        });

        var seeded = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
        Guid sessionId;
        Guid outboxId;
        var staleLease = t0.AddSeconds(60);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var enqueued = await esign.EnqueueSessionAsync(
                new EnqueueEsignSessionRequest(
                    ApprovalSeed.ContractDocumentType,
                    seeded.ContractId,
                    seeded.PdfPath,
                    BuildTwoRounds(seeded.CustomerEmail),
                    IdentitySeed.Users.MinhAnh.Id,
                    "lease-key-1"),
                CancellationToken.None);
            sessionId = enqueued.Session.Id;
            outboxId = enqueued.OutboxEventId!.Value;

            var evt = await db.Set<OutboxEvent>().SingleAsync(o => o.Id == outboxId);
            evt.Status = OutboxEventStatuses.Processing;
            evt.LockedUntil = staleLease;
            await db.SaveChangesAsync();
        }

        // Before lease expires: must NOT reclaim
        clock.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal(0, (await ProcessBatchAsync(factory)).Claimed);

        // At lease expiration: MUST reclaim and converge cleanly
        clock.Advance(TimeSpan.FromSeconds(1));
        var reclaimed = await ProcessBatchAsync(factory);
        Assert.Equal(new SigningOutboxBatchResult(Claimed: 1, Succeeded: 1, Rescheduled: 0, Failed: 0, SkippedStale: 0), reclaimed);
        Assert.Equal([sessionId], provider.CreateAttempts);

        // Stale lease fencing check: late worker with old lease cannot overwrite reclaimed/processed event
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            Assert.Null(await esign.StartFromOutboxAsync(sessionId, outboxId, staleLease, CancellationToken.None));
            Assert.False(await esign.RecordDispatchRetryAsync(sessionId, outboxId, staleLease, 9, "stale retry", clock.GetUtcNow().AddSeconds(10), CancellationToken.None));
            Assert.False(await esign.RecordDispatchFailureAsync(sessionId, outboxId, staleLease, "stale failure", retriesExhausted: true, CancellationToken.None));

            var evt = await db.Set<OutboxEvent>().AsNoTracking().SingleAsync(o => o.Id == outboxId);
            Assert.Equal(OutboxEventStatuses.Processed, evt.Status);
            var session = await db.Set<EsignSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId);
            Assert.Equal(EsignSessionStatuses.Signing, session.Status);
        }
    }

    [Fact]
    public async Task Concurrent_processors_claim_disjoint_events_without_double_dispatch()
    {
        var provider = new ScriptedEsignProvider(createBehavior: (req, _) => $"TX-{req.SessionId:N}");
        await using var factory = CreateFactory(
            configureServices: services =>
            {
                services.RemoveAll<IEsignProvider>();
                services.AddSingleton<IEsignProvider>(provider);
            },
            extraSettings: new() { ["Outbox:BatchSize"] = "2" });

        var sessionIds = new List<Guid>(4);
        for (var i = 0; i < 4; i++)
        {
            var seeded = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
            await using var scope = factory.Services.CreateAsyncScope();
            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            var enqueued = await esign.EnqueueSessionAsync(
                new EnqueueEsignSessionRequest(
                    ApprovalSeed.ContractDocumentType,
                    seeded.ContractId,
                    seeded.PdfPath,
                    BuildTwoRounds(seeded.CustomerEmail),
                    IdentitySeed.Users.MinhAnh.Id,
                    $"concurrent-claim-key-{i}"),
                CancellationToken.None);
            sessionIds.Add(enqueued.Session.Id);
        }

        var batches = await Task.WhenAll(ProcessBatchAsync(factory), ProcessBatchAsync(factory));
        Assert.Equal(4, batches.Sum(b => b.Claimed));
        Assert.Equal(4, batches.Sum(b => b.Succeeded));
        Assert.All(batches, b => Assert.Equal(2, b.Claimed));
        Assert.Equal(sessionIds.OrderBy(id => id), provider.CreateAttempts.OrderBy(id => id));
    }

    [Fact]
    public async Task Failing_event_does_not_block_other_due_events_in_same_batch()
    {
        Guid failingSessionId = Guid.Empty;
        var provider = new ScriptedEsignProvider(createBehavior: (req, _) =>
            req.SessionId == failingSessionId
                ? throw new HttpRequestException("Session A temporary failure")
                : $"TX-B-{req.SessionId:N}");

        await using var factory = CreateFactory(services =>
        {
            services.RemoveAll<IEsignProvider>();
            services.AddSingleton<IEsignProvider>(provider);
        });

        var seedA = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
        var seedB = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
        Guid sessionBId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            failingSessionId = (await esign.EnqueueSessionAsync(
                new EnqueueEsignSessionRequest(ApprovalSeed.ContractDocumentType, seedA.ContractId, seedA.PdfPath, BuildTwoRounds(seedA.CustomerEmail), IdentitySeed.Users.MinhAnh.Id, "batch-a-1"),
                CancellationToken.None)).Session.Id;
            sessionBId = (await esign.EnqueueSessionAsync(
                new EnqueueEsignSessionRequest(ApprovalSeed.ContractDocumentType, seedB.ContractId, seedB.PdfPath, BuildTwoRounds(seedB.CustomerEmail), IdentitySeed.Users.MinhAnh.Id, "batch-b-1"),
                CancellationToken.None)).Session.Id;
        }

        var batch = await ProcessBatchAsync(factory);
        Assert.Equal(2, batch.Claimed);
        Assert.Equal(1, batch.Rescheduled);
        Assert.Equal(1, batch.Succeeded);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(EsignSessionStatuses.PendingSend, await db.Set<EsignSession>().Where(s => s.Id == failingSessionId).Select(s => s.Status).SingleAsync());
            Assert.Equal(EsignSessionStatuses.Signing, await db.Set<EsignSession>().Where(s => s.Id == sessionBId).Select(s => s.Status).SingleAsync());
        }
    }

    [Fact]
    public async Task Permanent_error_fails_immediately_and_host_cancellation_does_not_consume_retries()
    {
        var enabledProvider = new ScriptedEsignProvider(createBehavior: (_, _) => "TX-UNUSED");
        await using (var factory = CreateFactory(services =>
        {
            services.RemoveAll<IEsignProvider>();
            services.AddSingleton<IEsignProvider>(enabledProvider);
        }))
        {
            // (a) pdf_missing fails immediately on attempt 1 with RetryCount == 0
            var seeded = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
            Guid sessionId;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
                var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();
                sessionId = (await esign.EnqueueSessionAsync(
                    new EnqueueEsignSessionRequest(ApprovalSeed.ContractDocumentType, seeded.ContractId, seeded.PdfPath, BuildTwoRounds(seeded.CustomerEmail), IdentitySeed.Users.MinhAnh.Id, "perm-pdf-1"),
                    CancellationToken.None)).Session.Id;
                storage.Delete(seeded.PdfPath);
            }

            var batch = await ProcessBatchAsync(factory);
            Assert.Equal(1, batch.Failed);

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var session = await db.Set<EsignSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId);
                Assert.Equal(EsignSessionStatuses.Failed, session.Status);
                Assert.Equal(0, session.RetryCount);
                var evt = await db.Set<OutboxEvent>().AsNoTracking()
                    .SingleAsync(o => o.RelatedEntityId == sessionId && o.EventType == EsignOutboxEventTypes.CreateTransaction);
                Assert.Equal(OutboxEventStatuses.Failed, evt.Status);
            }
        }

        // (b) provider_disabled fails immediately without consuming retries
        var disabledProvider = new ScriptedEsignProvider(createBehavior: (_, _) => "TX-UNUSED", enabled: false);
        await using (var factory = CreateFactory(services =>
        {
            services.RemoveAll<IEsignProvider>();
            services.AddSingleton<IEsignProvider>(disabledProvider);
        }))
        {
            var seeded = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
            Guid sessionId;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
                sessionId = (await esign.EnqueueSessionAsync(
                    new EnqueueEsignSessionRequest(ApprovalSeed.ContractDocumentType, seeded.ContractId, seeded.PdfPath, BuildTwoRounds(seeded.CustomerEmail), IdentitySeed.Users.MinhAnh.Id, "perm-disabled-1"),
                    CancellationToken.None)).Session.Id;
            }

            var batch = await ProcessBatchAsync(factory);
            Assert.Equal(1, batch.Failed);
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var session = await db.Set<EsignSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId);
                Assert.Equal(EsignSessionStatuses.Failed, session.Status);
                Assert.Equal(0, session.RetryCount);
            }
        }

        // (c) host cancellation propagates without incrementing RetryCount or failing session
        using var cts = new CancellationTokenSource();
        var cancelProvider = new ScriptedEsignProvider(createBehavior: (_, _) =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });
        await using (var factory = CreateFactory(services =>
        {
            services.RemoveAll<IEsignProvider>();
            services.AddSingleton<IEsignProvider>(cancelProvider);
        }))
        {
            var seeded = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
            Guid sessionId;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
                sessionId = (await esign.EnqueueSessionAsync(
                    new EnqueueEsignSessionRequest(ApprovalSeed.ContractDocumentType, seeded.ContractId, seeded.PdfPath, BuildTwoRounds(seeded.CustomerEmail), IdentitySeed.Users.MinhAnh.Id, "cancel-token-1"),
                    CancellationToken.None)).Session.Id;
            }

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                await using var scope = factory.Services.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<SigningOutboxProcessor>().ProcessDueBatchAsync(cts.Token);
            });

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var session = await db.Set<EsignSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId);
                Assert.Equal(EsignSessionStatuses.PendingSend, session.Status);
                Assert.Equal(0, session.RetryCount);
            }
        }
    }

    [Fact]
    public async Task Stale_create_event_and_cancel_transaction_and_notification_failure_isolation()
    {
        var t0 = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(t0);
        var cancelAttempts = 0;
        var provider = new ScriptedEsignProvider(
            createBehavior: (_, _) => "TX-CANCEL-TEST",
            cancelBehavior: (req, attempt) =>
            {
                cancelAttempts = attempt;
                Assert.StartsWith("cancel:", req.IdempotencyKey);
                if (attempt == 1)
                {
                    throw new HttpRequestException("Temporary cancel failure");
                }
            });
        var failingNotifier = new FlakyNotificationDispatcher(failTimes: 1);

        await using var factory = CreateFactory(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.RemoveAll<IEsignProvider>();
            services.AddSingleton<IEsignProvider>(provider);
            services.RemoveAll<ISigningNotificationDispatcher>();
            services.AddSingleton<ISigningNotificationDispatcher>(failingNotifier);
        });

        // (a) Stale CreateTransaction when session is already Cancelled
        var staleSeed = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
        Guid staleSessionId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            var enqueued = await esign.EnqueueSessionAsync(
                new EnqueueEsignSessionRequest(ApprovalSeed.ContractDocumentType, staleSeed.ContractId, staleSeed.PdfPath, BuildTwoRounds(staleSeed.CustomerEmail), IdentitySeed.Users.MinhAnh.Id, "stale-key-1"),
                CancellationToken.None);
            staleSessionId = enqueued.Session.Id;
            await esign.EnqueueCancelAsync(staleSessionId, IdentitySeed.Users.MinhAnh.Id, "Khách hàng đổi người đại diện.", CancellationToken.None);
        }

        // (d) Non-signing outbox event must stay untouched
        var otherEventId = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Set<OutboxEvent>().Add(new OutboxEvent
            {
                Id = otherEventId,
                EventType = "Notification.SendEmail",
                Payload = "{}",
                Status = OutboxEventStatuses.Pending,
                CreatedAt = t0,
            });
            await db.SaveChangesAsync();
        }

        var staleBatch = await ProcessBatchAsync(factory);
        Assert.Equal(1, staleBatch.SkippedStale);
        Assert.Empty(provider.CreateAttempts);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var staleSession = await db.Set<EsignSession>().AsNoTracking().SingleAsync(s => s.Id == staleSessionId);
            Assert.Equal(EsignSessionStatuses.Cancelled, staleSession.Status);
            var createEvt = await db.Set<OutboxEvent>().AsNoTracking()
                .SingleAsync(o => o.RelatedEntityId == staleSessionId && o.EventType == EsignOutboxEventTypes.CreateTransaction);
            Assert.Equal(OutboxEventStatuses.Processed, createEvt.Status);

            var unrelatedEvt = await db.Set<OutboxEvent>().AsNoTracking().SingleAsync(o => o.Id == otherEventId);
            Assert.Equal(OutboxEventStatuses.Pending, unrelatedEvt.Status);
        }

        // (c) Notification dispatcher failure retries independently without corrupting session/contract
        clock.Advance(TimeSpan.FromSeconds(10));
        await ProcessBatchAsync(factory);
        Assert.Equal(2, failingNotifier.Attempts);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var notifyEvt = await db.Set<OutboxEvent>().AsNoTracking()
                .SingleAsync(o => o.RelatedEntityId == staleSessionId && o.EventType == EsignOutboxEventTypes.SendNotification);
            Assert.Equal(OutboxEventStatuses.Processed, notifyEvt.Status);
            Assert.Equal(EsignSessionStatuses.Cancelled, await db.Set<EsignSession>().Where(s => s.Id == staleSessionId).Select(s => s.Status).SingleAsync());
            Assert.Equal(ContractStatus.Approved, await db.Set<Contract>().Where(c => c.Id == staleSeed.ContractId).Select(c => c.Status).SingleAsync());
        }

        // (b) CancelTransaction retries past 1 transient failure with fixed idempotency key
        var cancelSeed = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
        Guid cancelSessionId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            cancelSessionId = (await esign.EnqueueSessionAsync(
                new EnqueueEsignSessionRequest(ApprovalSeed.ContractDocumentType, cancelSeed.ContractId, cancelSeed.PdfPath, BuildTwoRounds(cancelSeed.CustomerEmail), IdentitySeed.Users.MinhAnh.Id, "cancel-tx-key-1"),
                CancellationToken.None)).Session.Id;
        }
        await ProcessBatchAsync(factory); // CreateTransaction -> Signing
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            await esign.EnqueueCancelAsync(cancelSessionId, IdentitySeed.Users.MinhAnh.Id, "Điều chỉnh điều khoản.", CancellationToken.None);
        }

        Assert.True((await ProcessBatchAsync(factory)).Rescheduled >= 1);
        clock.Advance(TimeSpan.FromSeconds(10));
        await ProcessBatchAsync(factory);
        Assert.Equal(2, cancelAttempts);
        Assert.Equal(2, provider.CancelIdempotencyKeys.Count);
        Assert.Equal(provider.CancelIdempotencyKeys[0], provider.CancelIdempotencyKeys[1]);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cancelEvt = await db.Set<OutboxEvent>().AsNoTracking()
                .SingleAsync(o => o.RelatedEntityId == cancelSessionId && o.EventType == EsignOutboxEventTypes.CancelTransaction);
            Assert.Equal(OutboxEventStatuses.Processed, cancelEvt.Status);
            Assert.Equal(EsignSessionStatuses.Cancelled, await db.Set<EsignSession>().Where(s => s.Id == cancelSessionId).Select(s => s.Status).SingleAsync());
            Assert.Equal(ContractStatus.Approved, await db.Set<Contract>().Where(c => c.Id == cancelSeed.ContractId).Select(c => c.Status).SingleAsync());
        }
    }

    [Fact]
    public async Task In_flight_cancel_during_create_transaction_saves_external_id_and_enqueues_cancel()
    {
        var t0 = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(t0);
        WebApplicationFactory<Program>? factoryRef = null;
        var cancelCalled = new List<EsignCancelTransactionRequest>();

        var provider = new ScriptedEsignProvider(
            createBehavior: (req, _) =>
            {
                using var scope = factoryRef!.Services.CreateScope();
                var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
                esign.EnqueueCancelAsync(
                    req.SessionId,
                    IdentitySeed.Users.MinhAnh.Id,
                    "Hủy trong lúc đang tạo giao dịch.",
                    CancellationToken.None).GetAwaiter().GetResult();
                return "TX-RACE-123";
            },
            cancelBehavior: (req, _) => cancelCalled.Add(req));

        await using var factory = CreateFactory(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.RemoveAll<IEsignProvider>();
            services.AddSingleton<IEsignProvider>(provider);
        });
        factoryRef = factory;

        var seeded = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
        Guid sessionId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            sessionId = (await esign.EnqueueSessionAsync(
                new EnqueueEsignSessionRequest(
                    ApprovalSeed.ContractDocumentType,
                    seeded.ContractId,
                    seeded.PdfPath,
                    BuildTwoRounds(seeded.CustomerEmail),
                    IdentitySeed.Users.MinhAnh.Id,
                    "inflight-cancel-key-1"),
                CancellationToken.None)).Session.Id;
        }

        var firstBatch = await ProcessBatchAsync(factory);
        Assert.Equal(1, firstBatch.SkippedStale);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var session = await db.Set<EsignSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId);
            Assert.Equal(EsignSessionStatuses.Cancelled, session.Status);
            Assert.Equal("TX-RACE-123", session.ExternalTransactionId);

            var createEvt = await db.Set<OutboxEvent>().AsNoTracking()
                .SingleAsync(o => o.RelatedEntityId == sessionId && o.EventType == EsignOutboxEventTypes.CreateTransaction);
            Assert.Equal(OutboxEventStatuses.Processed, createEvt.Status);

            var cancelEvt = await db.Set<OutboxEvent>().AsNoTracking()
                .SingleAsync(o => o.RelatedEntityId == sessionId && o.EventType == EsignOutboxEventTypes.CancelTransaction);
            Assert.Equal(OutboxEventStatuses.Pending, cancelEvt.Status);
        }

        // Subsequent poll dispatches the compensating CancelTransaction to the external provider
        await ProcessBatchAsync(factory);
        var cancelReq = Assert.Single(cancelCalled);
        Assert.Equal("TX-RACE-123", cancelReq.ExternalTransactionId);
        Assert.Equal("Hủy trong lúc đang tạo giao dịch.", cancelReq.Reason);
    }

    [Fact]
    public async Task Enqueue_session_validates_previous_session_id_and_deduplicates_before_reading_pdf()
    {
        await using var factory = CreateFactory();
        var seedA = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
        var seedB = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);

        await using var scope = factory.Services.CreateAsyncScope();
        var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();

        // Empty / missing PreviousSessionId
        var emptyPrev = await Assert.ThrowsAsync<EsignException>(() => esign.EnqueueSessionAsync(
            new EnqueueEsignSessionRequest(
                ApprovalSeed.ContractDocumentType,
                seedA.ContractId,
                seedA.PdfPath,
                BuildTwoRounds(seedA.CustomerEmail),
                IdentitySeed.Users.MinhAnh.Id,
                "prev-empty-1",
                PreviousSessionId: Guid.Empty),
            CancellationToken.None));
        Assert.Equal("esign.webhook.invalid_previous_session", emptyPrev.Code);

        var missingPrev = await Assert.ThrowsAsync<EsignException>(() => esign.EnqueueSessionAsync(
            new EnqueueEsignSessionRequest(
                ApprovalSeed.ContractDocumentType,
                seedA.ContractId,
                seedA.PdfPath,
                BuildTwoRounds(seedA.CustomerEmail),
                IdentitySeed.Users.MinhAnh.Id,
                "prev-missing-1",
                PreviousSessionId: Guid.NewGuid()),
            CancellationToken.None));
        Assert.Equal("esign.webhook.previous_session_not_found", missingPrev.Code);

        // Enqueue session on A (PendingSend)
        var firstReq = new EnqueueEsignSessionRequest(
            ApprovalSeed.ContractDocumentType,
            seedA.ContractId,
            seedA.PdfPath,
            BuildTwoRounds(seedA.CustomerEmail),
            IdentitySeed.Users.MinhAnh.Id,
            "prev-base-1");
        var first = await esign.EnqueueSessionAsync(firstReq, CancellationToken.None);

        // Mismatched document
        var mismatchPrev = await Assert.ThrowsAsync<EsignException>(() => esign.EnqueueSessionAsync(
            new EnqueueEsignSessionRequest(
                ApprovalSeed.ContractDocumentType,
                seedB.ContractId,
                seedB.PdfPath,
                BuildTwoRounds(seedB.CustomerEmail),
                IdentitySeed.Users.MinhAnh.Id,
                "prev-mismatch-1",
                PreviousSessionId: first.Session.Id),
            CancellationToken.None));
        Assert.Equal("esign.webhook.previous_session_mismatch", mismatchPrev.Code);

        // Cancel session on A, then resend with valid PreviousSessionId
        await esign.EnqueueCancelAsync(first.Session.Id, IdentitySeed.Users.MinhAnh.Id, "Cần đổi người ký.", CancellationToken.None);
        var resend = await esign.EnqueueSessionAsync(
            new EnqueueEsignSessionRequest(
                ApprovalSeed.ContractDocumentType,
                seedA.ContractId,
                seedA.PdfPath,
                BuildTwoRounds(seedA.CustomerEmail),
                IdentitySeed.Users.MinhAnh.Id,
                "prev-resend-1",
                PreviousSessionId: first.Session.Id),
            CancellationToken.None);
        Assert.Equal(first.Session.Id, resend.Session.PreviousSessionId);

        // Replay existing IdempotencyKey after PDF is deleted must still deduplicate cleanly
        storage.Delete(seedA.PdfPath);
        var replay = await esign.EnqueueSessionAsync(firstReq, CancellationToken.None);
        Assert.True(replay.Deduplicated);
        Assert.Equal(first.Session.Id, replay.Session.Id);

        // Cancel reason exceeding max length is rejected instead of truncated
        var tooLong = await Assert.ThrowsAsync<EsignException>(() =>
            esign.EnqueueCancelAsync(resend.Session.Id, IdentitySeed.Users.MinhAnh.Id, new string('x', 1001), CancellationToken.None));
        Assert.Equal("esign.webhook.reason_too_long", tooLong.Code);
    }

    [Fact]
    public async Task Per_item_lease_renewal_and_provider_timeout_keep_batch_healthy()
    {
        var t0 = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(t0);
        Guid slowTimeoutSessionId = Guid.Empty;
        var provider = new ScriptedEsignProvider(createBehavior: (req, _) =>
        {
            if (req.SessionId == slowTimeoutSessionId)
            {
                throw new OperationCanceledException("Simulated provider timeout");
            }

            // Advance clock by 45s during item 1 so item 2 relies on per-item lease renewal
            clock.Advance(TimeSpan.FromSeconds(45));
            return $"TX-RENEW-{req.SessionId:N}";
        });

        await using var factory = CreateFactory(
            configureServices: services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.RemoveAll<IEsignProvider>();
                services.AddSingleton<IEsignProvider>(provider);
            },
            extraSettings: new() { ["Outbox:LeaseDurationSeconds"] = "60" });

        var seedA = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
        var seedB = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
        Guid sessionAId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            sessionAId = (await esign.EnqueueSessionAsync(
                new EnqueueEsignSessionRequest(ApprovalSeed.ContractDocumentType, seedA.ContractId, seedA.PdfPath, BuildTwoRounds(seedA.CustomerEmail), IdentitySeed.Users.MinhAnh.Id, "lease-a-1"),
                CancellationToken.None)).Session.Id;
            slowTimeoutSessionId = (await esign.EnqueueSessionAsync(
                new EnqueueEsignSessionRequest(ApprovalSeed.ContractDocumentType, seedB.ContractId, seedB.PdfPath, BuildTwoRounds(seedB.CustomerEmail), IdentitySeed.Users.MinhAnh.Id, "lease-b-1"),
                CancellationToken.None)).Session.Id;
        }

        var batch = await ProcessBatchAsync(factory);
        Assert.Equal(2, batch.Claimed);
        Assert.Equal(1, batch.Succeeded);
        Assert.Equal(1, batch.Rescheduled);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(EsignSessionStatuses.Signing, await db.Set<EsignSession>().Where(s => s.Id == sessionAId).Select(s => s.Status).SingleAsync());
            var timedOutSession = await db.Set<EsignSession>().AsNoTracking().SingleAsync(s => s.Id == slowTimeoutSessionId);
            Assert.Equal(EsignSessionStatuses.PendingSend, timedOutSession.Status);
            Assert.Equal(1, timedOutSession.RetryCount);
            Assert.Equal("Dịch vụ ký điện tử quá thời gian phản hồi.", timedOutSession.FailureReason);
        }
    }

    [Fact]
    public void Outbox_options_rejects_non_finite_backoff_multiplier_and_defaults_worker_enabled()
    {
        var defaults = new OutboxOptions();
        Assert.True(defaults.WorkerEnabled);

        Assert.Throws<InvalidOperationException>(() => new OutboxOptions { BackoffMultiplier = double.NaN }.Validate());
        Assert.Throws<InvalidOperationException>(() => new OutboxOptions { BackoffMultiplier = double.PositiveInfinity }.Validate());
    }

    [Fact]
    public async Task Notification_dispatcher_routes_customer_round_with_customer_account_id_and_includes_decline_cancel_reasons()
    {
        await using var factory = CreateFactory();
        var seeded = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);

        Guid customerAccountId;
        Guid sessionId;
        Guid customerNotifyEventId;
        Guid declineEventId;
        Guid cancelEventId;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var customerId = await db.Set<Contract>()
                .Where(c => c.Id == seeded.ContractId)
                .Select(c => c.CustomerId)
                .SingleAsync();
            var customer = await db.Set<Customer>().SingleAsync(c => c.Id == customerId);
            customerAccountId = Guid.NewGuid();
            db.Set<CustomerAccount>().Add(new CustomerAccount
            {
                Id = customerAccountId,
                Email = seeded.CustomerEmail,
                PasswordHash = "hash",
                CompanyName = customer.Name,
                TaxCode = customer.TaxCode,
                ContactName = customer.ContactPerson,
                CustomerId = customer.Id,
                Status = "Active",
            });
            await db.SaveChangesAsync();

            var now = DateTimeOffset.UtcNow;
            sessionId = Guid.NewGuid();
            var rounds = new List<EsignSignRoundItem>
            {
                new(1, EsignSignerParties.Director, "Giám đốc", "director@abc.vn", IdentitySeed.Users.MinhAnh.Id, EsignSignRoundStatuses.Signed, now),
                new(2, EsignSignerParties.Customer, "Khách hàng", seeded.CustomerEmail, customerAccountId, EsignSignRoundStatuses.InProgress, null),
            };
            db.Set<EsignSession>().Add(new EsignSession
            {
                Id = sessionId,
                DocumentType = ApprovalSeed.ContractDocumentType,
                DocumentId = seeded.ContractId,
                PdfFilePath = seeded.PdfPath,
                PdfHash = new string('a', 64),
                IdempotencyKey = $"cust-notify-{Guid.NewGuid():N}",
                Status = EsignSessionStatuses.Signing,
                SignRounds = JsonSerializer.Serialize(rounds, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = now,
            });

            customerNotifyEventId = Guid.NewGuid();
            declineEventId = Guid.NewGuid();
            cancelEventId = Guid.NewGuid();
            var customerDeclineEventId = Guid.NewGuid();
            var resendRequestEventId = Guid.NewGuid();
            db.Set<OutboxEvent>().AddRange(
                new OutboxEvent
                {
                    Id = customerNotifyEventId,
                    EventType = EsignOutboxEventTypes.SendNotification,
                    RelatedEntityType = nameof(EsignSession),
                    RelatedEntityId = sessionId,
                    Status = OutboxEventStatuses.Pending,
                    NextAttemptAt = now,
                    CreatedAt = now,
                    Payload = JsonSerializer.Serialize(new { sessionId, purpose = "SigningRequested", roundOrder = 2 }),
                },
                new OutboxEvent
                {
                    Id = declineEventId,
                    EventType = EsignOutboxEventTypes.SendNotification,
                    RelatedEntityType = nameof(EsignSession),
                    RelatedEntityId = sessionId,
                    Status = OutboxEventStatuses.Pending,
                    NextAttemptAt = now,
                    CreatedAt = now,
                    Payload = JsonSerializer.Serialize(new { sessionId, purpose = "SigningDeclined", reason = "Sai điều khoản phạt." }),
                },
                new OutboxEvent
                {
                    Id = cancelEventId,
                    EventType = EsignOutboxEventTypes.SendNotification,
                    RelatedEntityType = nameof(EsignSession),
                    RelatedEntityId = sessionId,
                    Status = OutboxEventStatuses.Pending,
                    NextAttemptAt = now,
                    CreatedAt = now,
                    Payload = JsonSerializer.Serialize(new { sessionId, purpose = "SigningSessionCancelled", reason = "Đổi người ký." }),
                },
                new OutboxEvent
                {
                    Id = customerDeclineEventId,
                    EventType = EsignOutboxEventTypes.SendNotification,
                    RelatedEntityType = nameof(EsignSession),
                    RelatedEntityId = sessionId,
                    Status = OutboxEventStatuses.Pending,
                    NextAttemptAt = now,
                    CreatedAt = now,
                    Payload = JsonSerializer.Serialize(new { sessionId, purpose = "CustomerSigningDeclined", reason = "Sai đơn giá phụ lục." }),
                },
                new OutboxEvent
                {
                    Id = resendRequestEventId,
                    EventType = EsignOutboxEventTypes.SendNotification,
                    RelatedEntityType = nameof(EsignSession),
                    RelatedEntityId = sessionId,
                    Status = OutboxEventStatuses.Pending,
                    NextAttemptAt = now,
                    CreatedAt = now,
                    Payload = JsonSerializer.Serialize(new { sessionId, purpose = "SigningResendRequested", reason = "Liên kết ký đã hết hạn." }),
                });
            await db.SaveChangesAsync();
        }

        await ProcessBatchAsync(factory);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var notifications = await db.Set<Notification>().AsNoTracking()
                .Where(n => n.RelatedEntityId == sessionId)
                .ToListAsync();

            var customerNotification = Assert.Single(notifications, n => n.NotificationType == "SigningRequested");
            Assert.Null(customerNotification.RecipientUserId);
            Assert.Equal(customerAccountId, customerNotification.RecipientCustomerAccountId);

            var declineNotification = Assert.Single(notifications, n => n.NotificationType == "SigningDeclined");
            Assert.Equal(IdentitySeed.Users.MinhAnh.Id, declineNotification.RecipientUserId);
            Assert.Contains("từ chối ký", declineNotification.Title, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Sai điều khoản phạt.", declineNotification.Message);

            var cancelNotification = Assert.Single(notifications, n => n.NotificationType == "SigningSessionCancelled");
            Assert.Equal(IdentitySeed.Users.MinhAnh.Id, cancelNotification.RecipientUserId);
            Assert.Contains("hủy", cancelNotification.Title, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Đổi người ký.", cancelNotification.Message);

            var customerDeclineNotification = Assert.Single(notifications, n => n.NotificationType == "CustomerSigningDeclined");
            Assert.Equal(IdentitySeed.Users.MinhAnh.Id, customerDeclineNotification.RecipientUserId);
            Assert.Contains("Khách hàng từ chối ký", customerDeclineNotification.Title, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Sai đơn giá phụ lục.", customerDeclineNotification.Message);

            var resendNotification = Assert.Single(notifications, n => n.NotificationType == "SigningResendRequested");
            Assert.Equal(IdentitySeed.Users.MinhAnh.Id, resendNotification.RecipientUserId);
            Assert.Contains("đề nghị gửi lại", resendNotification.Title, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Liên kết ký đã hết hạn.", resendNotification.Message);
        }
    }

    [Fact]
    public async Task MockEsignProvider_cancel_transaction_validates_enabled_and_external_transaction_id()
    {
        var disabledProvider = new MockEsignProvider(
            new StubHostEnvironment(Environments.Development),
            Options.Create(new EsignMockWebhookOptions { Enabled = false }));
        var disabledEx = await Assert.ThrowsAsync<EsignException>(() =>
            disabledProvider.CancelTransactionAsync(
                new EsignCancelTransactionRequest(Guid.NewGuid(), "TX-1", "key-1", "Cancel"),
                CancellationToken.None));
        Assert.Equal("esign.provider.disabled", disabledEx.Code);

        var enabledProvider = new MockEsignProvider(
            new StubHostEnvironment(Environments.Development),
            Options.Create(new EsignMockWebhookOptions { Enabled = true }));
        var missingTxEx = await Assert.ThrowsAsync<EsignException>(() =>
            enabledProvider.CancelTransactionAsync(
                new EsignCancelTransactionRequest(Guid.NewGuid(), "   ", "key-2", "Cancel"),
                CancellationToken.None));
        Assert.Equal("esign.provider.invalid_transaction", missingTxEx.Code);

        await enabledProvider.CancelTransactionAsync(
            new EsignCancelTransactionRequest(Guid.NewGuid(), "TX-1", "key-3", "Cancel"),
            CancellationToken.None);
    }

    [Fact]
    public async Task Hosted_background_worker_automatically_retries_and_completes_signing_dispatch()
    {
        var provider = new ScriptedEsignProvider(createBehavior: (_, attempt) =>
            attempt == 1 ? throw new HttpRequestException("First attempt failed") : "TX-HOSTED-OK");

        await using var factory = CreateFactory(
            configureServices: services =>
            {
                services.RemoveAll<IEsignProvider>();
                services.AddSingleton<IEsignProvider>(provider);
            },
            extraSettings: new()
            {
                ["Outbox:WorkerEnabled"] = "true",
                ["Outbox:PollingIntervalSeconds"] = "1",
                ["Outbox:InitialRetryDelaySeconds"] = "1",
                ["Outbox:BackoffMultiplier"] = "1.0",
            });

        var seeded = await SeedApprovedContractWithPdfAsync(factory, IdentitySeed.Users.MinhAnh.Id);
        Guid sessionId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var esign = scope.ServiceProvider.GetRequiredService<EsignService>();
            sessionId = (await esign.EnqueueSessionAsync(
                new EnqueueEsignSessionRequest(
                    ApprovalSeed.ContractDocumentType,
                    seeded.ContractId,
                    seeded.PdfPath,
                    BuildTwoRounds(seeded.CustomerEmail),
                    IdentitySeed.Users.MinhAnh.Id,
                    "hosted-worker-key-1"),
                CancellationToken.None)).Session.Id;
        }

        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < deadline)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var status = await db.Set<EsignSession>().AsNoTracking()
                .Where(s => s.Id == sessionId).Select(s => s.Status).SingleAsync();
            if (status == EsignSessionStatuses.Signing)
            {
                var createEvt = await db.Set<OutboxEvent>().AsNoTracking()
                    .SingleAsync(o => o.RelatedEntityId == sessionId && o.EventType == EsignOutboxEventTypes.CreateTransaction);
                Assert.Equal(OutboxEventStatuses.Processed, createEvt.Status);
                Assert.Equal([sessionId, sessionId], provider.CreateAttempts);
                return;
            }

            await Task.Delay(250);
        }

        Assert.Fail("Hosted SigningOutboxWorker did not retry and complete the signing session within 15 seconds.");
    }

    private static async Task<SigningOutboxBatchResult> ProcessBatchAsync(WebApplicationFactory<Program> factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var processor = scope.ServiceProvider.GetRequiredService<SigningOutboxProcessor>();
        return await processor.ProcessDueBatchAsync(CancellationToken.None);
    }

    private static async Task AssertSessionAndContractAsync(
        WebApplicationFactory<Program> factory,
        Guid sessionId,
        Guid contractId,
        string expectedSessionStatus,
        int expectedRetryCount,
        DateTimeOffset expectedNextAttemptAt)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var session = await db.Set<EsignSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId);
        Assert.Equal(expectedSessionStatus, session.Status);
        Assert.Equal(expectedRetryCount, session.RetryCount);
        Assert.NotNull(session.FailureReason);

        var evt = await db.Set<OutboxEvent>().AsNoTracking()
            .SingleAsync(o => o.RelatedEntityId == sessionId && o.EventType == EsignOutboxEventTypes.CreateTransaction);
        Assert.Equal(OutboxEventStatuses.Pending, evt.Status);
        Assert.Equal(expectedNextAttemptAt, evt.NextAttemptAt);

        Assert.Equal(ContractStatus.Approved, await db.Set<Contract>()
            .Where(c => c.Id == contractId).Select(c => c.Status).SingleAsync());
    }

    private sealed class ScriptedEsignProvider(
        Func<EsignTransactionRequest, int, string> createBehavior,
        Action<EsignCancelTransactionRequest, int>? cancelBehavior = null,
        bool enabled = true) : IEsignProvider
    {
        private int _createCount;
        private int _cancelCount;

        public bool Enabled => enabled;
        public List<Guid> CreateAttempts { get; } = [];
        public List<string> CancelIdempotencyKeys { get; } = [];

        public Task<string> CreateTransactionAsync(EsignTransactionRequest request, CancellationToken cancellationToken)
        {
            var attempt = Interlocked.Increment(ref _createCount);
            lock (CreateAttempts)
            {
                CreateAttempts.Add(request.SessionId);
            }

            return Task.FromResult(createBehavior(request, attempt));
        }

        public Task CancelTransactionAsync(EsignCancelTransactionRequest request, CancellationToken cancellationToken)
        {
            var attempt = Interlocked.Increment(ref _cancelCount);
            lock (CancelIdempotencyKeys)
            {
                CancelIdempotencyKeys.Add(request.IdempotencyKey);
            }

            cancelBehavior?.Invoke(request, attempt);
            return Task.CompletedTask;
        }

        public EsignCallback ReadCallback(byte[] body, IHeaderDictionary headers) => throw new NotSupportedException();
    }

    private sealed class FlakyNotificationDispatcher(int failTimes) : ISigningNotificationDispatcher
    {
        public int Attempts { get; private set; }

        public Task DispatchAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
        {
            Attempts++;
            if (Attempts <= failTimes)
            {
                throw new HttpRequestException($"Notification service failure #{Attempts}");
            }

            return Task.CompletedTask;
        }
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

        var taxSeq = Interlocked.Increment(ref _taxCodeSequence);
        db.Set<Customer>().Add(new Customer
        {
            Id = customerId,
            Code = $"KH-{suffix}",
            Name = $"Khách hàng {suffix}",
            TaxCode = $"0312{taxSeq:D6}",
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

    internal sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Qtkd.Api.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    internal sealed class ManualTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtc.ToUniversalTime();

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);

        public void SetUtcNow(DateTimeOffset value) => _utcNow = value.ToUniversalTime();
    }
}
