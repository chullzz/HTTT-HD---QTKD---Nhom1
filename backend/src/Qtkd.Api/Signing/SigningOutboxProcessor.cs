using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using Npgsql;
using NpgsqlTypes;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Signing;

public sealed record SigningOutboxBatchResult(
    int Claimed,
    int Succeeded,
    int Rescheduled,
    int Failed,
    int SkippedStale);

public sealed class SigningOutboxProcessor(
    AppDbContext db,
    EsignService esignService,
    IEsignProvider provider,
    ISigningNotificationDispatcher notificationDispatcher,
    IOptions<OutboxOptions> outboxOptions,
    IOptions<EsignMockWebhookOptions> esignOptions,
    TimeProvider clock,
    ILogger<SigningOutboxProcessor> logger)
{
    private const int MaxErrorLength = 1000;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly HashSet<string> PermanentErrorCodes = new(StringComparer.Ordinal)
    {
        "esign.webhook.pdf_missing",
        "esign.webhook.invalid_pdf",
        "esign.webhook.hash_mismatch",
        "esign.webhook.session_not_ready",
        "esign.webhook.provider_disabled",
        "esign.webhook.invalid_transaction",
        "esign.provider.disabled",
        "esign.provider.invalid_transaction",
        "esign.session.not_found",
    };

    private sealed record CreateTransactionPayload(Guid SessionId);

    private sealed record CancelTransactionPayload(
        Guid SessionId,
        string? ExternalTransactionId,
        string? Reason,
        string? IdempotencyKey);

    public async Task<SigningOutboxBatchResult> ProcessDueBatchAsync(CancellationToken cancellationToken)
    {
        var options = outboxOptions.Value;
        var now = TruncateToMicroseconds(clock.GetUtcNow());
        var lockedUntil = now.AddSeconds(options.LeaseDurationSeconds);

        var claimedIds = await ClaimDueBatchAsync(now, lockedUntil, options.BatchSize, cancellationToken);
        if (claimedIds.Count == 0)
        {
            return new SigningOutboxBatchResult(0, 0, 0, 0, 0);
        }

        var succeeded = 0;
        var rescheduled = 0;
        var failed = 0;
        var skippedStale = 0;

        foreach (var outboxId in claimedIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            db.ChangeTracker.Clear();

            var outbox = await db.Set<OutboxEvent>().AsNoTracking()
                .SingleOrDefaultAsync(o => o.Id == outboxId, cancellationToken);
            if (outbox is null || !EsignService.HoldsLease(outbox, lockedUntil))
            {
                continue;
            }

            var itemNow = TruncateToMicroseconds(clock.GetUtcNow());
            var itemLockedUntil = itemNow.AddSeconds(options.LeaseDurationSeconds);
            if (!await TryRenewLeaseAsync(outboxId, lockedUntil, itemLockedUntil, cancellationToken))
            {
                continue;
            }

            var outcome = outbox.EventType switch
            {
                EsignOutboxEventTypes.CreateTransaction => await ProcessCreateTransactionAsync(outbox, itemLockedUntil, options, cancellationToken),
                EsignOutboxEventTypes.CancelTransaction => await ProcessCancelTransactionAsync(outbox, itemLockedUntil, options, cancellationToken),
                EsignOutboxEventTypes.SendNotification => await ProcessSendNotificationAsync(outbox, itemLockedUntil, options, cancellationToken),
                _ => EventOutcome.LeaseLost,
            };

            switch (outcome)
            {
                case EventOutcome.Succeeded:
                    succeeded++;
                    break;
                case EventOutcome.Rescheduled:
                    rescheduled++;
                    break;
                case EventOutcome.Failed:
                    failed++;
                    break;
                case EventOutcome.SkippedStale:
                    skippedStale++;
                    break;
            }
        }

        return new SigningOutboxBatchResult(claimedIds.Count, succeeded, rescheduled, failed, skippedStale);
    }

    private enum EventOutcome
    {
        Succeeded,
        Rescheduled,
        Failed,
        SkippedStale,
        LeaseLost,
    }

    private async Task<List<Guid>> ClaimDueBatchAsync(
        DateTimeOffset now,
        DateTimeOffset lockedUntil,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var claimed = new List<Guid>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = (NpgsqlCommand)connection.CreateCommand();
        command.Transaction = (NpgsqlTransaction)transaction.GetDbTransaction();
        command.CommandText = """
            WITH due AS (
                SELECT id
                FROM outbox_events
                WHERE event_type = ANY(@eventTypes)
                  AND (
                      (status = 'Pending' AND (next_attempt_at IS NULL OR next_attempt_at <= @now))
                      OR (status = 'Processing' AND locked_until IS NOT NULL AND locked_until <= @now)
                  )
                ORDER BY COALESCE(next_attempt_at, created_at), created_at, id
                FOR UPDATE SKIP LOCKED
                LIMIT @batchSize
            )
            UPDATE outbox_events o
            SET status = 'Processing', locked_until = @lockedUntil
            FROM due
            WHERE o.id = due.id
            RETURNING o.id;
            """;

        command.Parameters.Add(new NpgsqlParameter("eventTypes", NpgsqlDbType.Array | NpgsqlDbType.Text)
        {
            Value = EsignOutboxEventTypes.All,
        });
        command.Parameters.Add(new NpgsqlParameter("now", NpgsqlDbType.TimestampTz) { Value = now });
        command.Parameters.Add(new NpgsqlParameter("lockedUntil", NpgsqlDbType.TimestampTz) { Value = lockedUntil });
        command.Parameters.Add(new NpgsqlParameter("batchSize", NpgsqlDbType.Integer) { Value = batchSize });

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            claimed.Add(reader.GetGuid(0));
        }

        await reader.CloseAsync();
        await transaction.CommitAsync(cancellationToken);
        return claimed;
    }

    private async Task<EventOutcome> ProcessCreateTransactionAsync(
        OutboxEvent outbox,
        DateTimeOffset lockedUntil,
        OutboxOptions options,
        CancellationToken cancellationToken)
    {
        var payload = TryDeserialize<CreateTransactionPayload>(outbox.Payload);
        var sessionId = payload?.SessionId is { } pid && pid != Guid.Empty
            ? pid
            : outbox.RelatedEntityId ?? Guid.Empty;

        if (sessionId == Guid.Empty)
        {
            return await TryMarkOutboxFailedAsync(outbox.Id, lockedUntil, "Thiếu mã Phiên ký trong sự kiện tạo giao dịch.", cancellationToken);
        }

        var session = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken);
        if (session is null)
        {
            return await TryMarkOutboxFailedAsync(outbox.Id, lockedUntil, "Không tìm thấy Phiên ký điện tử.", cancellationToken);
        }

        if (session.Status != EsignSessionStatuses.PendingSend)
        {
            return await TryMarkOutboxStaleProcessedAsync(outbox.Id, lockedUntil, cancellationToken);
        }

        try
        {
            using var providerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            providerCts.CancelAfter(TimeSpan.FromSeconds(esignOptions.Value.TimeoutSeconds));
            var result = await esignService.StartFromOutboxAsync(sessionId, outbox.Id, lockedUntil, cancellationToken, providerCts.Token);
            if (result is null)
            {
                return EventOutcome.LeaseLost;
            }

            return result.Status == EsignSessionStatuses.Cancelled
                ? EventOutcome.SkippedStale
                : EventOutcome.Succeeded;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (EsignException ex) when (ex.Code == "esign.webhook.session_changed")
        {
            db.ChangeTracker.Clear();
            var reloaded = await db.Set<EsignSession>().AsNoTracking()
                .SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken);
            if (reloaded is not null && reloaded.Status != EsignSessionStatuses.PendingSend)
            {
                return await TryMarkOutboxStaleProcessedAsync(outbox.Id, lockedUntil, cancellationToken);
            }

            return await HandleCreateTransientErrorAsync(sessionId, outbox, lockedUntil, options, ex, cancellationToken);
        }
        catch (EsignException ex) when (IsPermanent(ex))
        {
            db.ChangeTracker.Clear();
            var recorded = await esignService.RecordDispatchFailureAsync(
                sessionId, outbox.Id, lockedUntil, ex.Message, retriesExhausted: false, cancellationToken);
            return recorded ? EventOutcome.Failed : EventOutcome.LeaseLost;
        }
        catch (Exception ex)
        {
            return await HandleCreateTransientErrorAsync(sessionId, outbox, lockedUntil, options, ex, cancellationToken);
        }
    }

    private async Task<EventOutcome> HandleCreateTransientErrorAsync(
        Guid sessionId,
        OutboxEvent outbox,
        DateTimeOffset lockedUntil,
        OutboxOptions options,
        Exception ex,
        CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var errorText = FormatError(ex);
        if (options.CanRetry(outbox.RetryCount))
        {
            var nextRetry = outbox.RetryCount + 1;
            var nextAttemptAt = TruncateToMicroseconds(clock.GetUtcNow().Add(options.GetRetryDelay(nextRetry)));
            var saved = await esignService.RecordDispatchRetryAsync(
                sessionId, outbox.Id, lockedUntil, nextRetry, errorText, nextAttemptAt, cancellationToken);
            if (!saved)
            {
                return EventOutcome.LeaseLost;
            }

            logger.LogWarning(ex, "Gửi tạo giao dịch ký thất bại tạm thời cho Phiên ký {SessionId} (lần thử lại {Retry}/{Max}).",
                sessionId, nextRetry, options.MaxRetries);
            return EventOutcome.Rescheduled;
        }

        var failed = await esignService.RecordDispatchFailureAsync(
            sessionId, outbox.Id, lockedUntil, errorText, retriesExhausted: true, cancellationToken);
        if (!failed)
        {
            return EventOutcome.LeaseLost;
        }

        logger.LogError(ex, "Gửi tạo giao dịch ký thất bại hoàn toàn cho Phiên ký {SessionId} sau {Max} lần thử lại.",
            sessionId, options.MaxRetries);
        return EventOutcome.Failed;
    }

    private async Task<EventOutcome> ProcessCancelTransactionAsync(
        OutboxEvent outbox,
        DateTimeOffset lockedUntil,
        OutboxOptions options,
        CancellationToken cancellationToken)
    {
        var payload = TryDeserialize<CancelTransactionPayload>(outbox.Payload);
        var sessionId = payload?.SessionId is { } pid && pid != Guid.Empty
            ? pid
            : outbox.RelatedEntityId ?? Guid.Empty;

        if (sessionId == Guid.Empty)
        {
            return await TryMarkOutboxFailedAsync(outbox.Id, lockedUntil, "Thiếu mã Phiên ký trong sự kiện hủy giao dịch.", cancellationToken);
        }

        var session = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken);
        if (session is null)
        {
            return await TryMarkOutboxFailedAsync(outbox.Id, lockedUntil, "Không tìm thấy Phiên ký điện tử.", cancellationToken);
        }

        var externalTxId = !string.IsNullOrWhiteSpace(payload?.ExternalTransactionId)
            ? payload.ExternalTransactionId.Trim()
            : session.ExternalTransactionId;

        if (session.Status != EsignSessionStatuses.Cancelled || string.IsNullOrWhiteSpace(externalTxId))
        {
            return await TryMarkOutboxStaleProcessedAsync(outbox.Id, lockedUntil, cancellationToken);
        }

        try
        {
            var reason = string.IsNullOrWhiteSpace(payload?.Reason)
                ? session.FailureReason ?? "Hủy Phiên ký điện tử."
                : payload.Reason.Trim();

            var cancelKey = string.IsNullOrWhiteSpace(payload?.IdempotencyKey)
                ? $"cancel:{outbox.Id:N}"
                : payload.IdempotencyKey.Trim();
            using var providerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            providerCts.CancelAfter(TimeSpan.FromSeconds(esignOptions.Value.TimeoutSeconds));
            await provider.CancelTransactionAsync(
                new EsignCancelTransactionRequest(session.Id, externalTxId, cancelKey, reason),
                providerCts.Token);

            var now = clock.GetUtcNow();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var tracked = await LoadOutboxForUpdateAsync(outbox.Id, cancellationToken);
            if (tracked is null || !EsignService.HoldsLease(tracked, lockedUntil))
            {
                return EventOutcome.LeaseLost;
            }

            EsignService.MarkOutboxProcessed(tracked, now);
            db.Set<SystemAuditLog>().Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                Action = "CancelElectronicSigningTransaction",
                EntityType = nameof(EsignSession),
                EntityId = session.Id,
                StatusBefore = session.Status,
                StatusAfter = session.Status,
                ChangesJson = JsonSerializer.Serialize(new { externalTransactionId = externalTxId }, JsonOptions),
                CreatedAt = now,
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return EventOutcome.Succeeded;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (EsignException ex) when (IsPermanent(ex))
        {
            db.ChangeTracker.Clear();
            logger.LogError(ex, "Hủy giao dịch ký thất bại vĩnh viễn cho Phiên ký {SessionId} (OutboxEvent {OutboxEventId}).",
                session.Id, outbox.Id);
            return await TryMarkOutboxFailedAsync(outbox.Id, lockedUntil, ex.Message, cancellationToken);
        }
        catch (Exception ex)
        {
            return await HandleStandaloneRetryOrFailAsync(outbox, lockedUntil, options, ex, isNotification: false, cancellationToken);
        }
    }

    private async Task<EventOutcome> ProcessSendNotificationAsync(
        OutboxEvent outbox,
        DateTimeOffset lockedUntil,
        OutboxOptions options,
        CancellationToken cancellationToken)
    {
        try
        {
            var now = clock.GetUtcNow();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var tracked = await LoadOutboxForUpdateAsync(outbox.Id, cancellationToken);
            if (tracked is null || !EsignService.HoldsLease(tracked, lockedUntil))
            {
                return EventOutcome.LeaseLost;
            }

            await notificationDispatcher.DispatchAsync(tracked, cancellationToken);
            EsignService.MarkOutboxProcessed(tracked, now);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return EventOutcome.Succeeded;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return await HandleStandaloneRetryOrFailAsync(outbox, lockedUntil, options, ex, isNotification: true, cancellationToken);
        }
    }

    private async Task<EventOutcome> HandleStandaloneRetryOrFailAsync(
        OutboxEvent outbox,
        DateTimeOffset lockedUntil,
        OutboxOptions options,
        Exception ex,
        bool isNotification,
        CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var now = clock.GetUtcNow();
        var errorText = EsignService.Truncate(FormatError(ex, isNotification), MaxErrorLength);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var tracked = await LoadOutboxForUpdateAsync(outbox.Id, cancellationToken);
        if (tracked is null || !EsignService.HoldsLease(tracked, lockedUntil))
        {
            return EventOutcome.LeaseLost;
        }

        if (options.CanRetry(tracked.RetryCount))
        {
            var nextRetry = tracked.RetryCount + 1;
            tracked.Status = OutboxEventStatuses.Pending;
            tracked.RetryCount = nextRetry;
            tracked.LastAttemptAt = now;
            tracked.NextAttemptAt = TruncateToMicroseconds(now.Add(options.GetRetryDelay(nextRetry)));
            tracked.LockedUntil = null;
            tracked.LastError = errorText;

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            logger.LogWarning(ex, "Xử lý sự kiện Outbox {OutboxEventId} ({EventType}) thất bại tạm thời (lần thử lại {Retry}/{Max}).",
                outbox.Id, outbox.EventType, nextRetry, options.MaxRetries);
            return EventOutcome.Rescheduled;
        }

        tracked.Status = OutboxEventStatuses.Failed;
        tracked.LastAttemptAt = now;
        tracked.NextAttemptAt = null;
        tracked.LockedUntil = null;
        tracked.ProcessedAt = now;
        tracked.LastError = errorText;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogError(ex, "Sự kiện Outbox {OutboxEventId} ({EventType}) thất bại sau {Max} lần thử lại.",
            outbox.Id, outbox.EventType, options.MaxRetries);
        return EventOutcome.Failed;
    }

    private async Task<EventOutcome> TryMarkOutboxStaleProcessedAsync(
        Guid outboxId,
        DateTimeOffset lockedUntil,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var tracked = await LoadOutboxForUpdateAsync(outboxId, cancellationToken);
        if (tracked is null || !EsignService.HoldsLease(tracked, lockedUntil))
        {
            return EventOutcome.LeaseLost;
        }

        EsignService.MarkOutboxProcessed(tracked, now);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return EventOutcome.SkippedStale;
    }

    private async Task<EventOutcome> TryMarkOutboxFailedAsync(
        Guid outboxId,
        DateTimeOffset lockedUntil,
        string errorMessage,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var tracked = await LoadOutboxForUpdateAsync(outboxId, cancellationToken);
        if (tracked is null || !EsignService.HoldsLease(tracked, lockedUntil))
        {
            return EventOutcome.LeaseLost;
        }

        tracked.Status = OutboxEventStatuses.Failed;
        tracked.LastAttemptAt = now;
        tracked.NextAttemptAt = null;
        tracked.LockedUntil = null;
        tracked.ProcessedAt = now;
        tracked.LastError = EsignService.Truncate(errorMessage, MaxErrorLength);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return EventOutcome.Failed;
    }

    private async Task<bool> TryRenewLeaseAsync(
        Guid outboxEventId,
        DateTimeOffset expectedLockedUntil,
        DateTimeOffset newLockedUntil,
        CancellationToken cancellationToken)
    {
        if (expectedLockedUntil == newLockedUntil)
        {
            return true;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var tracked = await LoadOutboxForUpdateAsync(outboxEventId, cancellationToken);
        if (tracked is null || !EsignService.HoldsLease(tracked, expectedLockedUntil))
        {
            return false;
        }

        tracked.LockedUntil = newLockedUntil;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<OutboxEvent?> LoadOutboxForUpdateAsync(Guid outboxEventId, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM outbox_events WHERE id = {outboxEventId} FOR UPDATE", cancellationToken);
        return await db.Set<OutboxEvent>().SingleOrDefaultAsync(o => o.Id == outboxEventId, cancellationToken);
    }

    private static bool IsPermanent(EsignException ex) => PermanentErrorCodes.Contains(ex.Code);

    private static string FormatError(Exception ex, bool isNotification = false)
    {
        if (ex is EsignException esignEx && !string.IsNullOrWhiteSpace(esignEx.Message))
        {
            return esignEx.Message.Trim();
        }

        if (isNotification)
        {
            return "Không thể gửi thông báo do lỗi hệ thống nội bộ.";
        }

        return ex switch
        {
            TimeoutException or OperationCanceledException => "Dịch vụ ký điện tử quá thời gian phản hồi.",
            HttpRequestException => "Không thể kết nối tới dịch vụ ký điện tử.",
            _ => "Dịch vụ ký điện tử gặp lỗi tạm thời trong quá trình xử lý.",
        };
    }

    private static T? TryDeserialize<T>(string json) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static DateTimeOffset TruncateToMicroseconds(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        var truncatedTicks = utc.Ticks - (utc.Ticks % 10);
        return new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
    }
}
