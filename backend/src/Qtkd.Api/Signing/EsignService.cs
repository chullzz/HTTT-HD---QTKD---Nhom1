using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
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

public sealed class EsignService(
    AppDbContext db,
    IAttachmentStorage storage,
    IEsignProvider provider,
    TimeProvider clock,
    IEnumerable<ISigningDocumentHandler>? documentHandlers = null)
{
    private static readonly TimeSpan MaxCallbackClockSkew = TimeSpan.FromMinutes(5);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Start dispatch for a prepared session. A provider failure leaves it available for retry.</summary>
    public async Task<EsignTransaction> StartAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        if (!provider.Enabled)
        {
            throw Conflict("provider_disabled", "Dịch vụ ký điện tử chưa được bật.");
        }

        var snapshot = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(session => session.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();

        if (snapshot.Status != EsignSessionStatuses.PendingSend && snapshot.ExternalTransactionId is not null)
        {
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
        if (await pdf.ReadAtLeastAsync(header, header.Length, false, cancellationToken) != header.Length ||
            !header.AsSpan().SequenceEqual("%PDF-"u8))
        {
            throw Conflict("invalid_pdf", "Tệp của Phiên ký không phải PDF.");
        }

        pdf.Position = 0;
        var pdfHash = Convert.ToHexStringLower(await SHA256.HashDataAsync(pdf, cancellationToken));
        if (!string.IsNullOrEmpty(snapshot.PdfHash) && !HashMatches(snapshot.PdfHash, pdfHash))
        {
            throw Conflict("hash_mismatch", "Bản PDF đã thay đổi sau khi tạo Phiên ký.");
        }

        pdf.Position = 0;
        var externalId = await provider.CreateTransactionAsync(
            new EsignTransactionRequest(snapshot.Id, pdfHash, pdf, rounds), cancellationToken);
        if (string.IsNullOrWhiteSpace(externalId) || externalId.Length > 100)
        {
            throw Conflict("invalid_transaction", "Mã giao dịch của Dịch vụ ký điện tử không hợp lệ.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var session = await LoadForUpdateAsync(sessionId, cancellationToken);

        if (session.Status != EsignSessionStatuses.PendingSend && session.ExternalTransactionId == externalId &&
            HashMatches(session.PdfHash, pdfHash))
        {
            return ToTransaction(session, externalId);
        }

        if (session.Status != EsignSessionStatuses.PendingSend || session.PdfFilePath != snapshot.PdfFilePath ||
            session.PdfHash != snapshot.PdfHash || session.SignRounds != snapshot.SignRounds)
        {
            throw Conflict("session_changed", "Phiên ký đã thay đổi khi tạo giao dịch.");
        }

        var firstOrder = rounds.Min(round => round.Order);
        var first = rounds.FindIndex(round => round.Order == firstOrder);
        rounds[first] = rounds[first] with { Status = EsignSignRoundStatuses.InProgress };
        var now = clock.GetUtcNow();
        session.PdfHash = pdfHash;
        session.ExternalTransactionId = externalId;
        session.UpdatedAt = now;
        session.Status = EsignSessionStatuses.Signing;
        session.SignRounds = JsonSerializer.Serialize(rounds, JsonOptions);
        AddAudit(session, EsignSessionStatuses.PendingSend, "StartElectronicSigning", now);
        AddEvent(session, EsignOutboxEventTypes.SendNotification, "SigningRequested", rounds[first].Order, now);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToTransaction(session, externalId);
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
        var documentHandler = documentHandlers?.FirstOrDefault(item =>
            string.Equals(item.DocumentType, session.DocumentType, StringComparison.OrdinalIgnoreCase));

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
                if (documentHandler is not null)
                {
                    await documentHandler.OnSigningCompletedAsync(session.DocumentId, now, cancellationToken);
                }

                AddEvent(session, EsignOutboxEventTypes.SendNotification, "SigningCompleted", round.Order, now);
            }
            else
            {
                rounds[rounds.IndexOf(next)] = next with { Status = EsignSignRoundStatuses.InProgress };
                AddEvent(session, EsignOutboxEventTypes.SendNotification, "SigningRequested", next.Order, now);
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
                : reason;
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

                if (string.Equals(round.Party, EsignSignerParties.Director, StringComparison.OrdinalIgnoreCase)
                    && documentHandler is not null)
                {
                    await documentHandler.OnDirectorDeclinedSigningAsync(
                        session.DocumentId,
                        round.SignerUserId ?? Guid.Empty,
                        message,
                        now,
                        cancellationToken);
                }
            }

            session.Status = declined ? EsignSessionStatuses.Cancelled : EsignSessionStatuses.Failed;
            session.FailureReason = message;
            AddEvent(session, EsignOutboxEventTypes.SendNotification, "SigningStopped", round.Order, now);
        }

        session.SignRounds = JsonSerializer.Serialize(rounds, JsonOptions);
        session.UpdatedAt = now;
        AddAudit(session, previousStatus, "ApplyElectronicSigningCallback", now, callback.RoundOrder);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new EsignCallbackResult(session.Status, Duplicate: false, now);
    }

    private async Task<EsignSession> LoadForUpdateAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM esign_sessions WHERE id = {sessionId} FOR UPDATE", cancellationToken);
        return await db.Set<EsignSession>().SingleOrDefaultAsync(session => session.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();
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

    private void AddAudit(EsignSession session, string previousStatus, string action, DateTimeOffset now, int? roundOrder = null) =>
        db.Set<SystemAuditLog>().Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            Action = action,
            EntityType = nameof(EsignSession),
            EntityId = session.Id,
            StatusBefore = previousStatus,
            StatusAfter = session.Status,
            ChangesJson = JsonSerializer.Serialize(new { roundOrder }, JsonOptions),
            CreatedAt = now,
        });

    private void AddEvent(EsignSession session, string eventType, string purpose, int roundOrder, DateTimeOffset now) =>
        db.Set<OutboxEvent>().Add(new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = eventType,
            RelatedEntityType = nameof(EsignSession),
            RelatedEntityId = session.Id,
            Payload = JsonSerializer.Serialize(
                new { sessionId = session.Id, session.DocumentType, session.DocumentId, purpose, roundOrder, session.Status },
                JsonOptions),
            CreatedAt = now,
        });

    private static List<EsignSignRoundItem> ReadRounds(EsignSession session) =>
        JsonSerializer.Deserialize<List<EsignSignRoundItem>>(session.SignRounds, JsonOptions) ?? [];

    private static bool HashMatches(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static EsignTransaction ToTransaction(EsignSession session, string externalId) =>
        new(session.Id, externalId, session.PdfHash, session.Status);

    private static EsignException SessionNotFound() => new(EsignError.NotFound, "esign.session.not_found",
        "Không tìm thấy Phiên ký điện tử.");

    private static EsignException Conflict(string code, string message) =>
        new(EsignError.Conflict, $"esign.webhook.{code}", message);
}
