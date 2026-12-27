using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Qtkd.Api.Attachments;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Signing;

public enum EsignError
{
    Invalid,
    NotFound,
    Conflict,
    Unauthorized,
    Forbidden,
    PayloadTooLarge
}

public sealed class EsignException(EsignError error, string code, string message) : Exception(message)
{
    public EsignError Error { get; } = error;
    public string Code { get; } = code;
}

public sealed record EsignTransaction(Guid SessionId, string ExternalTransactionId, string PdfHash, string Status);

public sealed record EsignCallbackResult(string Status, bool Duplicate, DateTimeOffset ReceivedAtUtc);

public sealed record EnqueueEsignSessionRequest(
    string DocumentType,
    Guid DocumentId,
    string PdfFilePath,
    IReadOnlyList<EsignSignRoundItem> Rounds,
    Guid CreatedBy,
    string? IdempotencyKey = null,
    Guid? PreviousSessionId = null);

public sealed record EnqueueEsignSessionResult(
    EsignSession Session,
    Guid? OutboxEventId,
    bool Deduplicated);

public sealed record EsignOutboxEventSummary(
    Guid Id,
    string EventType,
    string Status,
    int RetryCount,
    DateTimeOffset? LastAttemptAt,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? ProcessedAt,
    string? LastError,
    DateTimeOffset CreatedAt);

public sealed record EsignSessionDispatchStatus(
    Guid SessionId,
    string DocumentType,
    Guid DocumentId,
    string Status,
    string StatusLabel,
    int RetryCount,
    int MaxRetries,
    string? FailureReason,
    DateTimeOffset? NextAttemptAt,
    string? ExternalTransactionId,
    Guid CreatedBy,
    IReadOnlyList<EsignOutboxEventSummary> OutboxEvents);

public sealed class EsignService(
    AppDbContext db,
    IAttachmentStorage storage,
    IEsignProvider provider,
    TimeProvider clock,
    IOptions<OutboxOptions> outboxOptions,
    IEnumerable<ISigningDocumentHandler>? documentHandlers = null)
{
    private const int MaxErrorLength = 1000;
    private static readonly TimeSpan MaxCallbackClockSkew = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Persist a new <see cref="EsignSession"/> in <c>PendingSend</c>, its <see cref="SystemAuditLog"/>,
    /// and its <c>EsignSession.CreateTransaction</c> <see cref="OutboxEvent"/> atomically (APR-07, ADR 0015).
    /// </summary>
    public async Task<EnqueueEsignSessionResult> EnqueueSessionAsync(
        EnqueueEsignSessionRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.DocumentType) || request.DocumentType.Trim().Length > 50)
        {
            throw Invalid("invalid_document_type", "Loại hồ sơ không hợp lệ.");
        }

        if (request.DocumentId == Guid.Empty || request.CreatedBy == Guid.Empty)
        {
            throw Invalid("invalid_request", "Thông tin hồ sơ hoặc người tạo phiên ký không hợp lệ.");
        }

        if (string.IsNullOrWhiteSpace(request.PdfFilePath) || request.PdfFilePath.Trim().Length > 500)
        {
            throw Invalid("invalid_pdf_path", "Đường dẫn tệp PDF không hợp lệ.");
        }

        if (request.Rounds is null || request.Rounds.Count == 0)
        {
            throw Invalid("invalid_rounds", "Phiên ký phải có ít nhất một Lượt ký.");
        }

        var normalizedRounds = new List<EsignSignRoundItem>(request.Rounds.Count);
        foreach (var round in request.Rounds.OrderBy(r => r.Order))
        {
            if (round.Order <= 0 || string.IsNullOrWhiteSpace(round.SignerEmail) || string.IsNullOrWhiteSpace(round.SignerName))
            {
                throw Invalid("invalid_rounds", "Thông tin người ký hoặc thứ tự Lượt ký không hợp lệ.");
            }

            normalizedRounds.Add(round with
            {
                SignerName = round.SignerName.Trim(),
                SignerEmail = round.SignerEmail.Trim(),
                Status = EsignSignRoundStatuses.Pending,
                SignedAt = null,
                CallbackEventId = null,
            });
        }

        if (normalizedRounds.Select(r => r.Order).Distinct().Count() != normalizedRounds.Count)
        {
            throw Invalid("invalid_rounds", "Thứ tự các Lượt ký phải là duy nhất.");
        }

        var documentType = request.DocumentType.Trim();
        var pdfFilePath = request.PdfFilePath.Trim();
        var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? Guid.NewGuid().ToString("N")
            : request.IdempotencyKey.Trim();

        if (idempotencyKey.Length > 100)
        {
            throw Invalid("invalid_idempotency_key", "Khóa chống gửi trùng vượt quá 100 ký tự.");
        }

        var existingBeforeRead = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(
                s => s.DocumentType == documentType
                    && s.DocumentId == request.DocumentId
                    && s.IdempotencyKey == idempotencyKey,
                cancellationToken);

        if (existingBeforeRead is not null)
        {
            var existingOutboxId = await FindCreateOutboxEventIdAsync(existingBeforeRead.Id, cancellationToken);
            return new EnqueueEsignSessionResult(existingBeforeRead, existingOutboxId, Deduplicated: true);
        }

        var pdfHash = await ComputeValidatedPdfHashAsync(pdfFilePath, cancellationToken);
        var now = clock.GetUtcNow();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var existingByKey = await db.Set<EsignSession>().AsNoTracking()
                .SingleOrDefaultAsync(
                    s => s.DocumentType == documentType
                        && s.DocumentId == request.DocumentId
                        && s.IdempotencyKey == idempotencyKey,
                    cancellationToken);

            if (existingByKey is not null)
            {
                var existingOutboxId = await FindCreateOutboxEventIdAsync(existingByKey.Id, cancellationToken);
                return new EnqueueEsignSessionResult(existingByKey, existingOutboxId, Deduplicated: true);
            }

            var hasActive = await db.Set<EsignSession>().AsNoTracking()
                .AnyAsync(
                    s => s.DocumentType == documentType
                        && s.DocumentId == request.DocumentId
                        && EsignSessionStatuses.ActiveStatuses.Contains(s.Status),
                    cancellationToken);

            if (hasActive)
            {
                throw Conflict("active_exists", "Hồ sơ đang có một Phiên ký hoạt động.");
            }

            if (request.PreviousSessionId is { } previousSessionId)
            {
                if (previousSessionId == Guid.Empty)
                {
                    throw Invalid("invalid_previous_session", "Mã Phiên ký trước đó không hợp lệ.");
                }

                var previous = await db.Set<EsignSession>().AsNoTracking()
                    .SingleOrDefaultAsync(s => s.Id == previousSessionId, cancellationToken)
                    ?? throw new EsignException(EsignError.NotFound, "esign.webhook.previous_session_not_found",
                        "Không tìm thấy Phiên ký trước đó.");

                if (previous.DocumentType != documentType || previous.DocumentId != request.DocumentId)
                {
                    throw Conflict("previous_session_mismatch", "Phiên ký trước đó không thuộc cùng hồ sơ.");
                }

                if (previous.Status is not (EsignSessionStatuses.Failed or EsignSessionStatuses.Cancelled))
                {
                    throw Conflict("previous_session_not_finished", "Phiên ký trước đó chưa kết thúc ở trạng thái thất bại hoặc đã hủy.");
                }
            }

            var session = new EsignSession
            {
                Id = Guid.NewGuid(),
                DocumentType = documentType,
                DocumentId = request.DocumentId,
                PdfFilePath = pdfFilePath,
                PdfHash = pdfHash,
                IdempotencyKey = idempotencyKey,
                Status = EsignSessionStatuses.PendingSend,
                RetryCount = 0,
                PreviousSessionId = request.PreviousSessionId,
                SignRounds = JsonSerializer.Serialize(normalizedRounds, JsonOptions),
                CreatedBy = request.CreatedBy,
                CreatedAt = now,
            };

            var createEvent = new OutboxEvent
            {
                Id = Guid.NewGuid(),
                EventType = EsignOutboxEventTypes.CreateTransaction,
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = session.Id,
                Status = OutboxEventStatuses.Pending,
                RetryCount = 0,
                NextAttemptAt = now,
                CreatedAt = now,
                Payload = JsonSerializer.Serialize(new
                {
                    sessionId = session.Id,
                    documentType = session.DocumentType,
                    documentId = session.DocumentId,
                    idempotencyKey = session.Id.ToString("N"),
                }, JsonOptions),
            };

            db.Set<EsignSession>().Add(session);
            db.Set<OutboxEvent>().Add(createEvent);
            AddAudit(session, null, "QueueElectronicSigning", now, userId: request.CreatedBy);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new EnqueueEsignSessionResult(session, createEvent.Id, Deduplicated: false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();

            var existingByKey = await db.Set<EsignSession>().AsNoTracking()
                .SingleOrDefaultAsync(
                    s => s.DocumentType == documentType
                        && s.DocumentId == request.DocumentId
                        && s.IdempotencyKey == idempotencyKey,
                    cancellationToken);

            if (existingByKey is not null)
            {
                var existingOutboxId = await FindCreateOutboxEventIdAsync(existingByKey.Id, cancellationToken);
                return new EnqueueEsignSessionResult(existingByKey, existingOutboxId, Deduplicated: true);
            }

            if (pg.ConstraintName == "ux_esign_sessions_active_document")
            {
                throw Conflict("active_exists", "Hồ sơ đang có một Phiên ký hoạt động.");
            }

            throw;
        }
    }

    /// <summary>
    /// Cancel a <c>PendingSend</c> or <c>Signing</c> session locally and enqueue provider cancellation asynchronously via Outbox.
    /// </summary>
    public async Task<EsignSession> EnqueueCancelAsync(
        Guid sessionId,
        Guid actorUserId,
        string reason,
        CancellationToken cancellationToken)
    {
        var trimmedReason = reason?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedReason))
        {
            throw Invalid("reason_required", "Vui lòng nhập lý do hủy Phiên ký.");
        }

        if (trimmedReason.Length > MaxErrorLength)
        {
            throw Invalid("reason_too_long", $"Lý do hủy Phiên ký không được vượt quá {MaxErrorLength} ký tự.");
        }

        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var session = await LoadForUpdateAsync(sessionId, cancellationToken);

        if (session.Status is not (EsignSessionStatuses.PendingSend or EsignSessionStatuses.Signing))
        {
            throw Conflict("cannot_cancel", "Chỉ có thể hủy Phiên ký đang Chờ gửi ký hoặc Đang ký.");
        }

        var previousStatus = session.Status;

        var rounds = ReadRounds(session);
        for (var i = 0; i < rounds.Count; i++)
        {
            if (rounds[i].Status is EsignSignRoundStatuses.Pending or EsignSignRoundStatuses.InProgress)
            {
                rounds[i] = rounds[i] with { Status = EsignSignRoundStatuses.Cancelled, Note = trimmedReason };
            }
        }

        session.Status = EsignSessionStatuses.Cancelled;
        session.FailureReason = trimmedReason;
        session.SignRounds = JsonSerializer.Serialize(rounds, JsonOptions);
        session.UpdatedAt = now;

        await NotifySigningStoppedAsync(session, actorUserId, trimmedReason, now, cancellationToken);
        AddAudit(session, previousStatus, "CancelElectronicSigning", now, userId: actorUserId);
        AddNotificationEvent(session, "SigningStopped", roundOrder: null, now, reason: trimmedReason, recipientUserId: session.CreatedBy);

        if (!string.IsNullOrWhiteSpace(session.ExternalTransactionId))
        {
            AddCancelTransactionEvent(session, session.ExternalTransactionId, trimmedReason, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return session;
    }

    /// <summary>Start dispatch for a prepared session. A provider failure leaves it available for retry.</summary>
    public Task<EsignTransaction> StartAsync(Guid sessionId, CancellationToken cancellationToken) =>
        StartInternalAsync(sessionId, outboxEventId: null, expectedLockedUntil: null, cancellationToken, cancellationToken)!;

    /// <summary>
    /// Start dispatch triggered by the Outbox worker and mark the <c>CreateTransaction</c> event <c>Processed</c>
    /// in the same transaction, fenced by <paramref name="expectedLockedUntil"/>. Returns <c>null</c> if the lease was lost.
    /// </summary>
    public Task<EsignTransaction?> StartFromOutboxAsync(
        Guid sessionId,
        Guid outboxEventId,
        DateTimeOffset expectedLockedUntil,
        CancellationToken cancellationToken,
        CancellationToken? providerCancellationToken = null) =>
        StartInternalAsync(sessionId, outboxEventId, expectedLockedUntil, cancellationToken, providerCancellationToken ?? cancellationToken);

    private async Task<EsignTransaction?> StartInternalAsync(
        Guid sessionId,
        Guid? outboxEventId,
        DateTimeOffset? expectedLockedUntil,
        CancellationToken cancellationToken,
        CancellationToken providerCancellationToken)
    {
        if (!provider.Enabled)
        {
            throw Conflict("provider_disabled", "Dịch vụ ký điện tử chưa được bật.");
        }

        var snapshot = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(session => session.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();

        if (snapshot.Status != EsignSessionStatuses.PendingSend && !string.IsNullOrWhiteSpace(snapshot.ExternalTransactionId))
        {
            if (outboxEventId is { } existingEvtId && expectedLockedUntil is { } existingLease)
            {
                var marked = await TryCompleteCreateEventIfLeaseHeldAsync(existingEvtId, existingLease, clock.GetUtcNow(), cancellationToken);
                if (!marked)
                {
                    return null;
                }
            }

            return ToTransaction(snapshot, snapshot.ExternalTransactionId);
        }

        var rounds = ReadRounds(snapshot);
        if (snapshot.Status != EsignSessionStatuses.PendingSend ||
            rounds.Count == 0 ||
            rounds.Any(round => round.Order <= 0 || round.Status != EsignSignRoundStatuses.Pending ||
                string.IsNullOrWhiteSpace(round.SignerEmail)) ||
            rounds.Select(round => round.Order).Distinct().Count() != rounds.Count)
        {
            throw Conflict("session_not_ready", "Phiên ký chưa đủ điều kiện tạo giao dịch.");
        }

        await using var pdf = storage.OpenRead(snapshot.PdfFilePath)
            ?? throw Conflict("pdf_missing", "Không tìm thấy bản PDF của Phiên ký.");

        var header = new byte[5];
        if (await pdf.ReadAtLeastAsync(header, header.Length, false, providerCancellationToken) != header.Length ||
            !header.AsSpan().SequenceEqual("%PDF-"u8))
        {
            throw Conflict("invalid_pdf", "Tệp của Phiên ký không phải PDF.");
        }

        pdf.Position = 0;
        var pdfHash = Convert.ToHexStringLower(await SHA256.HashDataAsync(pdf, providerCancellationToken));
        if (!string.IsNullOrEmpty(snapshot.PdfHash) && !HashMatches(snapshot.PdfHash, pdfHash))
        {
            throw Conflict("hash_mismatch", "Bản PDF đã thay đổi sau khi tạo Phiên ký.");
        }

        pdf.Position = 0;
        var externalId = await provider.CreateTransactionAsync(
            new EsignTransactionRequest(snapshot.Id, pdfHash, pdf, rounds), providerCancellationToken);
        if (string.IsNullOrWhiteSpace(externalId) || externalId.Length > 100)
        {
            throw Conflict("invalid_transaction", "Mã giao dịch của Dịch vụ ký điện tử không hợp lệ.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var session = await LoadForUpdateAsync(sessionId, cancellationToken);
        var now = clock.GetUtcNow();

        if (outboxEventId is { } evtId && expectedLockedUntil is { } lease)
        {
            var outbox = await LoadOutboxForUpdateAsync(evtId, cancellationToken);
            if (outbox is null || !HoldsLease(outbox, lease))
            {
                return null;
            }

            if (session.Status != EsignSessionStatuses.PendingSend && session.ExternalTransactionId == externalId &&
                HashMatches(session.PdfHash, pdfHash))
            {
                MarkOutboxProcessed(outbox, now);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return ToTransaction(session, externalId);
            }

            if (session.Status == EsignSessionStatuses.Cancelled && string.IsNullOrWhiteSpace(session.ExternalTransactionId))
            {
                session.ExternalTransactionId = externalId;
                session.UpdatedAt = now;
                AddCancelTransactionEvent(session, externalId, session.FailureReason ?? "Hủy Phiên ký điện tử.", now);
                MarkOutboxProcessed(outbox, now);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return ToTransaction(session, externalId);
            }

            if (session.Status != EsignSessionStatuses.PendingSend || session.PdfFilePath != snapshot.PdfFilePath ||
                session.PdfHash != snapshot.PdfHash || session.SignRounds != snapshot.SignRounds)
            {
                throw Conflict("session_changed", "Phiên ký đã thay đổi khi tạo giao dịch.");
            }

            MarkOutboxProcessed(outbox, now);
        }
        else
        {
            if (session.Status != EsignSessionStatuses.PendingSend && session.ExternalTransactionId == externalId &&
                HashMatches(session.PdfHash, pdfHash))
            {
                return ToTransaction(session, externalId);
            }

            if (session.Status == EsignSessionStatuses.Cancelled && string.IsNullOrWhiteSpace(session.ExternalTransactionId))
            {
                session.ExternalTransactionId = externalId;
                session.UpdatedAt = now;
                AddCancelTransactionEvent(session, externalId, session.FailureReason ?? "Hủy Phiên ký điện tử.", now);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return ToTransaction(session, externalId);
            }

            if (session.Status != EsignSessionStatuses.PendingSend || session.PdfFilePath != snapshot.PdfFilePath ||
                session.PdfHash != snapshot.PdfHash || session.SignRounds != snapshot.SignRounds)
            {
                throw Conflict("session_changed", "Phiên ký đã thay đổi khi tạo giao dịch.");
            }
        }

        var firstOrder = rounds.Min(round => round.Order);
        var first = rounds.FindIndex(round => round.Order == firstOrder);
        rounds[first] = rounds[first] with { Status = EsignSignRoundStatuses.InProgress };
        session.PdfHash = pdfHash;
        session.ExternalTransactionId = externalId;
        session.FailureReason = null;
        session.UpdatedAt = now;
        session.Status = EsignSessionStatuses.Signing;
        session.SignRounds = JsonSerializer.Serialize(rounds, JsonOptions);
        AddAudit(session, EsignSessionStatuses.PendingSend, "StartElectronicSigning", now, rounds[first].Order);
        AddNotificationEvent(session, "SigningRequested", rounds[first].Order, now);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToTransaction(session, externalId);
    }

    public async Task<bool> RecordDispatchRetryAsync(
        Guid sessionId,
        Guid outboxEventId,
        DateTimeOffset expectedLockedUntil,
        int nextRetryCount,
        string errorMessage,
        DateTimeOffset nextAttemptAt,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var truncatedError = Truncate(errorMessage, MaxErrorLength);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var session = await LoadForUpdateAsync(sessionId, cancellationToken);
        var outbox = await LoadOutboxForUpdateAsync(outboxEventId, cancellationToken);
        if (outbox is null || !HoldsLease(outbox, expectedLockedUntil))
        {
            return false;
        }

        if (session.Status != EsignSessionStatuses.PendingSend)
        {
            MarkOutboxProcessed(outbox, now);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }

        outbox.Status = OutboxEventStatuses.Pending;
        outbox.RetryCount = nextRetryCount;
        outbox.LastAttemptAt = now;
        outbox.NextAttemptAt = nextAttemptAt;
        outbox.LockedUntil = null;
        outbox.LastError = truncatedError;

        session.RetryCount = nextRetryCount;
        session.FailureReason = truncatedError;
        session.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> RecordDispatchFailureAsync(
        Guid sessionId,
        Guid outboxEventId,
        DateTimeOffset expectedLockedUntil,
        string errorMessage,
        bool retriesExhausted,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var session = await LoadForUpdateAsync(sessionId, cancellationToken);
        var outbox = await LoadOutboxForUpdateAsync(outboxEventId, cancellationToken);
        if (outbox is null || !HoldsLease(outbox, expectedLockedUntil))
        {
            return false;
        }

        if (session.Status != EsignSessionStatuses.PendingSend)
        {
            MarkOutboxProcessed(outbox, now);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }

        var trimmedError = string.IsNullOrWhiteSpace(errorMessage)
            ? "Dịch vụ ký điện tử gặp lỗi không xác định."
            : errorMessage.Trim();
        var finalReason = Truncate(
            retriesExhausted
                ? outbox.RetryCount == 0
                    ? $"Gửi yêu cầu ký thất bại (không có lượt thử lại): {trimmedError}"
                    : $"Gửi yêu cầu ký thất bại sau {outbox.RetryCount} lần thử lại: {trimmedError}"
                : trimmedError,
            MaxErrorLength);

        session.Status = EsignSessionStatuses.Failed;
        session.FailureReason = finalReason;
        session.RetryCount = outbox.RetryCount;
        session.UpdatedAt = now;
        await NotifySigningStoppedAsync(session, actorUserId: null, finalReason, now, cancellationToken);
        AddAudit(session, EsignSessionStatuses.PendingSend, "FailElectronicSigningDispatch", now);
        AddNotificationEvent(session, "SigningDispatchFailed", roundOrder: null, now, reason: finalReason, recipientUserId: session.CreatedBy);

        outbox.Status = OutboxEventStatuses.Failed;
        outbox.LastAttemptAt = now;
        outbox.NextAttemptAt = null;
        outbox.LockedUntil = null;
        outbox.ProcessedAt = now;
        outbox.LastError = finalReason;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<EsignSessionDispatchStatus> GetDispatchStatusAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();

        var events = await db.Set<OutboxEvent>().AsNoTracking()
            .Where(o => o.RelatedEntityType == nameof(EsignSession) && o.RelatedEntityId == sessionId)
            .OrderBy(o => o.CreatedAt)
            .ThenBy(o => o.Id)
            .ToListAsync(cancellationToken);

        var nextAttemptAt = events
            .Where(e => e.Status == OutboxEventStatuses.Pending && e.EventType == EsignOutboxEventTypes.CreateTransaction)
            .Select(e => e.NextAttemptAt)
            .OrderBy(t => t)
            .FirstOrDefault();

        var summaries = events.Select(e => new EsignOutboxEventSummary(
            e.Id,
            e.EventType,
            e.Status,
            e.RetryCount,
            e.LastAttemptAt,
            e.NextAttemptAt,
            e.ProcessedAt,
            e.LastError ?? TryReadLegacyLastError(e.Payload),
            e.CreatedAt)).ToList();

        return new EsignSessionDispatchStatus(
            session.Id,
            session.DocumentType,
            session.DocumentId,
            session.Status,
            GetStatusLabel(session.Status),
            session.RetryCount,
            outboxOptions.Value.MaxRetries,
            session.FailureReason,
            nextAttemptAt,
            session.ExternalTransactionId,
            session.CreatedBy,
            summaries);
    }

    public async Task<EsignCallbackResult> ApplyCallbackAsync(EsignCallback callback, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        ValidateCallback(callback, now);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var session = await LoadForUpdateAsync(callback.SessionId, cancellationToken);
        if (string.IsNullOrWhiteSpace(session.ExternalTransactionId) ||
            !string.Equals(session.ExternalTransactionId, callback.ExternalTransactionId, StringComparison.Ordinal))
        {
            throw Conflict("transaction_mismatch", "Mã giao dịch không khớp với Phiên ký.");
        }
        if (!HashMatches(session.PdfHash, callback.PdfHash))
        {
            throw Conflict("hash_mismatch", "Mã băm PDF trong callback không khớp với Phiên ký đã lưu.");
        }

        var rounds = ReadRounds(session);
        var index = rounds.FindIndex(round => round.Order == callback.RoundOrder &&
            string.Equals(round.SignerEmail, callback.SignerEmail, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            throw Conflict("signer_mismatch", "Người ký hoặc Lượt ký không khớp với Phiên ký.");
        }

        var round = rounds[index];
        if (round.CallbackEventId == callback.EventId ||
            session.Status is EsignSessionStatuses.Signed or EsignSessionStatuses.Failed or EsignSessionStatuses.Cancelled ||
            round.Status == EsignSignRoundStatuses.Signed)
        {
            return new EsignCallbackResult(session.Status, Duplicate: true, now);
        }

        if (session.Status != EsignSessionStatuses.Signing || round.Status != EsignSignRoundStatuses.InProgress ||
            rounds.Any(item => item.Order < round.Order && item.Status != EsignSignRoundStatuses.Signed) ||
            rounds.Any(item => item.CallbackEventId == callback.EventId))
        {
            throw Conflict("round_not_current", "Kết quả không thuộc Lượt ký đang chờ xử lý.");
        }
        if (session.CreatedAt - callback.OccurredAtUtc > MaxCallbackClockSkew ||
            rounds.Any(item => item.Order < round.Order && item.SignedAt > callback.OccurredAtUtc))
        {
            throw Conflict("invalid_timestamp", "Thời điểm ký không khớp với tiến độ của Phiên ký.");
        }

        var previousStatus = session.Status;

        if (callback.Outcome == EsignSignRoundStatuses.Signed)
        {
            rounds[index] = round with
            {
                Status = EsignSignRoundStatuses.Signed,
                SignedAt = callback.OccurredAtUtc.ToUniversalTime(),
                CallbackEventId = callback.EventId,
            };
            var next = rounds.Where(item => item.Status == EsignSignRoundStatuses.Pending)
                .OrderBy(item => item.Order).FirstOrDefault();
            if (next is null)
            {
                session.Status = EsignSessionStatuses.Signed;
                if (FindDocumentHandler(session) is { } documentHandler)
                {
                    await documentHandler.OnSigningCompletedAsync(session.DocumentId, now, cancellationToken);
                }

                AddNotificationEvent(session, "SigningCompleted", round.Order, now);
            }
            else
            {
                rounds[rounds.IndexOf(next)] = next with { Status = EsignSignRoundStatuses.InProgress };
                AddNotificationEvent(session, "SigningRequested", next.Order, now);
            }
        }
        else
        {
            var declined = callback.Outcome == EsignSignRoundStatuses.Declined;
            var reason = callback.FailureReason?.Trim();
            var message = string.IsNullOrWhiteSpace(reason)
                ? callback.Outcome switch
                {
                    EsignCallback.Expired => "Phiên ký đã hết hạn.",
                    EsignSignRoundStatuses.Declined => "Người ký đã từ chối.",
                    _ => "Dịch vụ ký điện tử báo ký thất bại.",
                }
                : Truncate(reason, MaxErrorLength);
            rounds[index] = round with
            {
                Status = declined ? EsignSignRoundStatuses.Declined : EsignSignRoundStatuses.Failed,
                SignedAt = null,
                Note = message,
                CallbackEventId = callback.EventId,
            };

            if (declined)
            {
                for (var i = 0; i < rounds.Count; i++)
                {
                    if (rounds[i].Status == EsignSignRoundStatuses.Pending)
                    {
                        rounds[i] = rounds[i] with { Status = EsignSignRoundStatuses.Cancelled };
                    }
                }
            }

            var declinedByUserId = declined
                && string.Equals(round.Party, EsignSignerParties.Director, StringComparison.OrdinalIgnoreCase)
                    ? round.SignerUserId
                    : null;
            await NotifySigningStoppedAsync(session, declinedByUserId, message, now, cancellationToken);
            session.Status = declined ? EsignSessionStatuses.Cancelled : EsignSessionStatuses.Failed;
            session.FailureReason = message;
            AddNotificationEvent(session, "SigningStopped", round.Order, now, reason: message);
        }

        session.SignRounds = JsonSerializer.Serialize(rounds, JsonOptions);
        session.UpdatedAt = now;
        AddAudit(session, previousStatus, "ApplyElectronicSigningCallback", now, callback.RoundOrder);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new EsignCallbackResult(session.Status, Duplicate: false, now);
    }

    private ISigningDocumentHandler? FindDocumentHandler(EsignSession session) =>
        documentHandlers?.FirstOrDefault(item =>
            string.Equals(item.DocumentType, session.DocumentType, StringComparison.OrdinalIgnoreCase));

    private Task NotifySigningStoppedAsync(
        EsignSession session, Guid? actorUserId, string reason, DateTimeOffset now, CancellationToken cancellationToken) =>
        FindDocumentHandler(session)?.OnSigningStoppedAsync(session.DocumentId, actorUserId, reason, now, cancellationToken)
        ?? Task.CompletedTask;

    private async Task<string> ComputeValidatedPdfHashAsync(string pdfFilePath, CancellationToken cancellationToken)
    {
        await using var pdf = storage.OpenRead(pdfFilePath)
            ?? throw Conflict("pdf_missing", "Không tìm thấy bản PDF của Phiên ký.");

        var header = new byte[5];
        if (await pdf.ReadAtLeastAsync(header, header.Length, false, cancellationToken) != header.Length ||
            !header.AsSpan().SequenceEqual("%PDF-"u8))
        {
            throw Conflict("invalid_pdf", "Tệp của Phiên ký không phải PDF.");
        }

        pdf.Position = 0;
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(pdf, cancellationToken));
    }

    private async Task<Guid?> FindCreateOutboxEventIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await db.Set<OutboxEvent>().AsNoTracking()
            .Where(o => o.RelatedEntityId == sessionId && o.EventType == EsignOutboxEventTypes.CreateTransaction)
            .OrderBy(o => o.CreatedAt)
            .Select(o => (Guid?)o.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<bool> TryCompleteCreateEventIfLeaseHeldAsync(
        Guid outboxEventId,
        DateTimeOffset expectedLockedUntil,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var outbox = await LoadOutboxForUpdateAsync(outboxEventId, cancellationToken);
        if (outbox is null || !HoldsLease(outbox, expectedLockedUntil))
        {
            return false;
        }

        MarkOutboxProcessed(outbox, now);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<EsignSession> LoadForUpdateAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM esign_sessions WHERE id = {sessionId} FOR UPDATE", cancellationToken);
        return await db.Set<EsignSession>().SingleOrDefaultAsync(session => session.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();
    }

    private async Task<OutboxEvent?> LoadOutboxForUpdateAsync(Guid outboxEventId, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM outbox_events WHERE id = {outboxEventId} FOR UPDATE", cancellationToken);
        return await db.Set<OutboxEvent>().SingleOrDefaultAsync(o => o.Id == outboxEventId, cancellationToken);
    }

    internal static bool HoldsLease(OutboxEvent outbox, DateTimeOffset expectedLockedUntil) =>
        outbox.Status == OutboxEventStatuses.Processing
        && outbox.LockedUntil.HasValue
        && Math.Abs((outbox.LockedUntil.Value.ToUniversalTime() - expectedLockedUntil.ToUniversalTime()).Ticks) < 10;

    internal static void MarkOutboxProcessed(OutboxEvent outbox, DateTimeOffset now)
    {
        outbox.Status = OutboxEventStatuses.Processed;
        outbox.LastAttemptAt = now;
        outbox.ProcessedAt = now;
        outbox.LockedUntil = null;
        outbox.NextAttemptAt = null;
        outbox.LastError = null;
    }

    private static void ValidateCallback(EsignCallback callback, DateTimeOffset now)
    {
        if (callback.SessionId == Guid.Empty || string.IsNullOrWhiteSpace(callback.EventId) ||
            callback.EventId.Length > 200 || string.IsNullOrWhiteSpace(callback.ExternalTransactionId) ||
            string.IsNullOrWhiteSpace(callback.SignerEmail) || callback.PdfHash is not { Length: 64 } ||
            !callback.PdfHash.All(Uri.IsHexDigit) || callback.RoundOrder <= 0 ||
            !EsignCallback.Supports(callback.Outcome) || callback.FailureReason is { Length: > 1000 } ||
            callback.OccurredAtUtc == default || callback.OccurredAtUtc - now > MaxCallbackClockSkew)
        {
            throw new EsignException(EsignError.Invalid, "esign.webhook.invalid_payload",
                "Dữ liệu webhook ký điện tử không hợp lệ.");
        }
    }

    private void AddAudit(
        EsignSession session,
        string? previousStatus,
        string action,
        DateTimeOffset now,
        int? roundOrder = null,
        Guid? userId = null) =>
        db.Set<SystemAuditLog>().Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Action = action,
            EntityType = nameof(EsignSession),
            EntityId = session.Id,
            StatusBefore = previousStatus,
            StatusAfter = session.Status,
            ChangesJson = JsonSerializer.Serialize(new { roundOrder }, JsonOptions),
            CreatedAt = now,
        });

    private void AddCancelTransactionEvent(
        EsignSession session,
        string externalTransactionId,
        string reason,
        DateTimeOffset now) =>
        db.Set<OutboxEvent>().Add(new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = EsignOutboxEventTypes.CancelTransaction,
            RelatedEntityType = nameof(EsignSession),
            RelatedEntityId = session.Id,
            Status = OutboxEventStatuses.Pending,
            RetryCount = 0,
            NextAttemptAt = now,
            CreatedAt = now,
            Payload = JsonSerializer.Serialize(new
            {
                sessionId = session.Id,
                externalTransactionId,
                reason = Truncate(reason, MaxErrorLength),
            }, JsonOptions),
        });

    private void AddNotificationEvent(
        EsignSession session,
        string purpose,
        int? roundOrder,
        DateTimeOffset now,
        string? reason = null,
        Guid? recipientUserId = null) =>
        db.Set<OutboxEvent>().Add(new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = EsignOutboxEventTypes.SendNotification,
            RelatedEntityType = nameof(EsignSession),
            RelatedEntityId = session.Id,
            Status = OutboxEventStatuses.Pending,
            RetryCount = 0,
            NextAttemptAt = now,
            Payload = JsonSerializer.Serialize(
                new
                {
                    sessionId = session.Id,
                    session.DocumentType,
                    session.DocumentId,
                    purpose,
                    roundOrder,
                    session.Status,
                    reason,
                    recipientUserId,
                },
                JsonOptions),
            CreatedAt = now,
        });

    private static string? TryReadLegacyLastError(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            if (doc.RootElement.TryGetProperty("lastError", out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                return prop.GetString();
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static string GetStatusLabel(string status) => status switch
    {
        EsignSessionStatuses.PendingSend => "Chờ gửi ký",
        EsignSessionStatuses.Signing => "Đang ký",
        EsignSessionStatuses.Signed => "Ký thành công",
        EsignSessionStatuses.Failed => "Ký thất bại",
        EsignSessionStatuses.Cancelled => "Hủy ký",
        _ => status,
    };

    internal static string Truncate(string value, int maxLength)
    {
        if (value.Length <= maxLength)
        {
            return value;
        }

        var cut = maxLength;
        if (cut > 0 && char.IsHighSurrogate(value[cut - 1]))
        {
            cut--;
        }

        return value[..cut];
    }

    private static List<EsignSignRoundItem> ReadRounds(EsignSession session) =>
        JsonSerializer.Deserialize<List<EsignSignRoundItem>>(session.SignRounds, JsonOptions) ?? [];

    private static bool HashMatches(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static EsignTransaction ToTransaction(EsignSession session, string externalId) =>
        new(session.Id, externalId, session.PdfHash, session.Status);

    private static EsignException SessionNotFound() => new(EsignError.NotFound, "esign.session.not_found",
        "Không tìm thấy Phiên ký điện tử.");

    private static EsignException Invalid(string code, string message) =>
        new(EsignError.Invalid, $"esign.webhook.{code}", message);

    private static EsignException Conflict(string code, string message) =>
        new(EsignError.Conflict, $"esign.webhook.{code}", message);
}
