using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Attachments;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Signing;

public sealed record SigningRoundDto(
    string Id,
    int OrderNo,
    int Order,
    string Party,
    string PartyLabel,
    Guid? SignerUserId,
    string SignerName,
    string SignerEmail,
    string? SignerTitle,
    string Status,
    DateTimeOffset? SignedAtUtc,
    string? Reason,
    string? SignatureProviderRef);

public sealed record DirectorCandidateDto(
    Guid UserId,
    string FullName,
    string Email,
    string? JobTitle);

public sealed record SigningSessionSummaryDto(
    Guid Id,
    string Code,
    string Status,
    string? ProviderTransactionId,
    string PdfFileName,
    string PdfHash,
    string? FailureReason,
    Guid? PreviousSessionId,
    IReadOnlyList<SigningRoundDto> SignRounds,
    Guid CreatedBy,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record SigningSessionDetailDto(
    Guid Id,
    string Code,
    string? ProviderTransactionId,
    string DocumentType,
    string DocumentTypeName,
    Guid DocumentId,
    string DocumentCode,
    string DocumentName,
    string DocumentStatus,
    int DocumentVersion,
    string CustomerName,
    string Status,
    string PdfFileName,
    string PdfHash,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? FailureReason,
    Guid? PreviousSessionId,
    bool IsVersionStale,
    bool IsDocumentRevoked,
    bool CanSign,
    bool CanDecline,
    bool CanCancel,
    bool CanResend,
    IReadOnlyList<SigningRoundDto> SignRounds,
    IReadOnlyList<DirectorCandidateDto> CandidateDirectors);

public sealed record DocumentSigningSessionsDto(
    string DocumentType,
    string DocumentTypeName,
    Guid DocumentId,
    string DocumentCode,
    string DocumentName,
    string DocumentStatus,
    int DocumentVersion,
    string CustomerName,
    bool CanManageSigning,
    SigningSessionDetailDto? CurrentSession,
    IReadOnlyList<SigningSessionSummaryDto> History,
    IReadOnlyList<DirectorCandidateDto> CandidateDirectors);

public sealed record PendingSigningSessionDto(
    Guid Id,
    string Code,
    string DocumentType,
    string DocumentTypeName,
    Guid DocumentId,
    string DocumentCode,
    string DocumentName,
    string CustomerName,
    int RoundOrder,
    int RoundCount,
    DateTimeOffset CreatedAtUtc);

public sealed record InitiateDirectorSignRequest(
    string? DocumentHash,
    int? DocumentVersion = null,
    bool? HasReviewedDocument = null,
    string? SignatureMethod = null,
    string? SignatureImageDataUrl = null);

public sealed record InitiateDirectorSignResponse(
    Guid SessionId,
    int RoundOrder,
    string ExternalTransactionId,
    string Status,
    bool AwaitingCallback,
    string? SigningUrl);

public sealed record DeclineDirectorSignRequest(string? Reason);

public sealed record CancelSigningSessionRequest(string? Reason);

public sealed record ResendSignerRoundInput(
    int Order,
    string? Party = null,
    Guid? SignerUserId = null,
    string? SignerName = null,
    string? SignerEmail = null);

public sealed record ResendSigningSessionRequest(
    IReadOnlyList<ResendSignerRoundInput>? SignRounds = null,
    string? Note = null);

public sealed record ResendSigningSessionResponse(
    SigningSessionDetailDto Session,
    Guid PreviousSessionId,
    bool Duplicate);

public sealed record SigningPdfFileResult(Stream Stream, string FileName, string PdfHash);

/// <summary>
/// Nghiệp vụ Phiên ký nội bộ (TASK-67, ADR 0015):
/// - UC-17 (PB-19): Ban Giám đốc xem lại PDF đúng mã băm, xác nhận ký (nhận kết quả bất đồng bộ qua callback APR-06)
///   hoặc từ chối ký kèm lý do; chặn tuyệt đối ký sai quyền / sai Lượt ký.
/// - UC-18 (PB-20): Người phụ trách Hồ sơ xem lịch sử Phiên ký, hủy Phiên ký đang chờ kèm lý do,
///   và gửi lại Phiên ký mới (cho phép đổi người ký) liên kết phiên cũ trong khi vẫn giữ nguyên kết quả phê duyệt.
/// </summary>
public sealed class InternalSigningService(
    AppDbContext db,
    ICurrentUser currentUser,
    IAttachmentStorage storage,
    IEsignProvider provider,
    IEnumerable<ISigningDocumentHandler> documentHandlers,
    TimeProvider clock)
{
    private const int MaxReasonLength = 1000;
    private const int MaxIdempotencyKeyLength = 100;
    private const int MaxSignerNameLength = 150;
    private const int MaxSignerEmailLength = 255;
    private const int MaxDrawnSignatureLength = 512_000;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<DocumentSigningSessionsDto> GetByDocumentAsync(
        string documentType,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        var normalizedType = documentType?.Trim() ?? string.Empty;
        var handler = FindHandler(normalizedType)
            ?? throw new EsignException(EsignError.Invalid, "esign.document.invalid_type",
                "Loại hồ sơ ký điện tử không hợp lệ.");

        var document = await handler.GetDocumentAsync(documentId, cancellationToken)
            ?? throw DocumentNotFound();

        var sessions = await db.Set<EsignSession>().AsNoTracking()
            .Where(item => item.DocumentType == handler.DocumentType && item.DocumentId == documentId)
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .ToListAsync(cancellationToken);

        var isDesignatedOnAnySession = sessions
            .SelectMany(ReadRounds)
            .Any(round => IsCurrentInternalSigner(round, currentUser.Id));

        if (!handler.CanView(document, currentUser) && !isDesignatedOnAnySession)
        {
            throw ForbiddenView();
        }

        var userTitles = await LoadUserJobTitlesAsync(
            sessions.SelectMany(ReadRounds)
                .Where(round => round.SignerUserId.HasValue)
                .Select(round => round.SignerUserId!.Value),
            cancellationToken);

        var canManage = handler.CanManageSigning(document, currentUser);
        var candidateDirectors = canManage
            ? await LoadCandidateDirectorsAsync(cancellationToken)
            : [];

        var activeSession = sessions.FirstOrDefault(item => EsignSessionStatuses.ActiveStatuses.Contains(item.Status));
        var currentEntity = activeSession ?? sessions.FirstOrDefault();
        var hasActiveSession = activeSession is not null;

        var currentDto = currentEntity is null
            ? null
            : BuildDetailDto(currentEntity, document, handler, hasActiveSession, userTitles, candidateDirectors);

        var history = sessions
            .Select(item => BuildSummaryDto(item, document.Code, userTitles))
            .ToList();

        return new DocumentSigningSessionsDto(
            DocumentType: document.DocumentType,
            DocumentTypeName: document.DocumentTypeName,
            DocumentId: document.DocumentId,
            DocumentCode: document.DocumentCodeOrFallback(),
            DocumentName: document.Name,
            DocumentStatus: document.Status,
            DocumentVersion: document.ContentVersion,
            CustomerName: document.CustomerName,
            CanManageSigning: canManage,
            CurrentSession: currentDto,
            History: history,
            CandidateDirectors: candidateDirectors);
    }

    public async Task<IReadOnlyList<PendingSigningSessionDto>> GetPendingForCurrentUserAsync(CancellationToken cancellationToken)
    {
        var signerFilter = JsonSerializer.Serialize(
            new[] { new { signerUserId = currentUser.Id, status = EsignSignRoundStatuses.InProgress } }, JsonOptions);
        var sessions = await db.Set<EsignSession>().AsNoTracking()
            .Where(item => item.Status == EsignSessionStatuses.Signing
                && EF.Functions.JsonContains(item.SignRounds, signerFilter))
            .OrderBy(item => item.CreatedAt)
            .ThenBy(item => item.Id)
            .ToListAsync(cancellationToken);

        var pending = new List<PendingSigningSessionDto>();
        foreach (var session in sessions)
        {
            var rounds = ReadRounds(session);
            var activeRound = FindActiveRound(rounds);
            if (activeRound is null || !IsCurrentDirectorSigner(activeRound, currentUser)
                || FindHandler(session.DocumentType) is not { } handler)
            {
                continue;
            }

            // Bỏ Hồ sơ đã thu hồi hoặc không còn ở trạng thái ký được, giống điều kiện CanSign.
            var document = await handler.GetDocumentAsync(session.DocumentId, cancellationToken);
            if (document is null || !document.IsApprovedForSigning || document.IsRevoked)
            {
                continue;
            }

            pending.Add(new PendingSigningSessionDto(
                Id: session.Id,
                Code: FormatSessionCode(session),
                DocumentType: document.DocumentType,
                DocumentTypeName: document.DocumentTypeName,
                DocumentId: document.DocumentId,
                DocumentCode: document.DocumentCodeOrFallback(),
                DocumentName: document.Name,
                CustomerName: document.CustomerName,
                RoundOrder: activeRound.Order,
                RoundCount: rounds.Count,
                CreatedAtUtc: session.CreatedAt));
        }

        return pending;
    }

    public async Task<SigningSessionDetailDto> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();

        var (handler, document) = await LoadDocumentAsync(session, cancellationToken);
        var rounds = ReadRounds(session);
        EnsureCanViewSession(document, handler, rounds, currentUser);

        var hasActiveSession = EsignSessionStatuses.ActiveStatuses.Contains(session.Status)
            || await db.Set<EsignSession>().AsNoTracking().AnyAsync(
                item => item.DocumentType == session.DocumentType
                    && item.DocumentId == session.DocumentId
                    && EsignSessionStatuses.ActiveStatuses.Contains(item.Status),
                cancellationToken);

        var userTitles = await LoadUserJobTitlesAsync(
            rounds.Where(round => round.SignerUserId.HasValue).Select(round => round.SignerUserId!.Value),
            cancellationToken);

        var canManage = handler.CanManageSigning(document, currentUser);
        var candidateDirectors = canManage
            ? await LoadCandidateDirectorsAsync(cancellationToken)
            : [];

        return BuildDetailDto(session, document, handler, hasActiveSession, userTitles, candidateDirectors);
    }

    public async Task<SigningPdfFileResult> OpenPdfAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();

        var (handler, document) = await LoadDocumentAsync(session, cancellationToken);
        var rounds = ReadRounds(session);
        EnsureCanViewSession(document, handler, rounds, currentUser);

        if (document.IsRevoked && session.Status != EsignSessionStatuses.Signed)
        {
            throw new EsignException(EsignError.Conflict, "esign.pdf.document_revoked",
                "Hồ sơ đã bị thu hồi hoặc hủy nên không thể mở Phiên ký này.");
        }

        if (session.Status == EsignSessionStatuses.PendingSend)
        {
            throw new EsignException(EsignError.Conflict, "esign.pdf.pending_send",
                "Phiên ký đang chờ khởi tạo giao dịch trên Dịch vụ ký điện tử.");
        }

        var (stream, verifiedHash) = await OpenAndVerifyPdfStreamAsync(session.PdfFilePath, session.PdfHash, cancellationToken);
        var fileName = ExtractPdfFileName(session.PdfFilePath, document.Code);
        return new SigningPdfFileResult(stream, fileName, verifiedHash);
    }

    public async Task<InitiateDirectorSignResponse> InitiateDirectorSignAsync(
        Guid sessionId,
        InitiateDirectorSignRequest request,
        string? idempotencyKey,
        Uri? requestBaseUri,
        CancellationToken cancellationToken)
    {
        var normalizedKey = NormalizeOptionalIdempotencyKey(idempotencyKey);

        var snapshot = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();

        var (handler, document) = await LoadDocumentAsync(snapshot, cancellationToken);
        var snapshotRounds = ReadRounds(snapshot);

        // Chặn người dùng không liên quan khi phiên không còn Đang ký; nếu có quyền xem thì báo đúng xung đột trạng thái.
        if (snapshot.Status != EsignSessionStatuses.Signing)
        {
            EnsureCanViewSession(document, handler, snapshotRounds, currentUser);
            throw new EsignException(EsignError.Conflict, "esign.sign.session_not_signing",
                "Chỉ có thể ký khi Phiên ký đang ở trạng thái Đang ký.");
        }

        var activeRound = FindActiveRound(snapshotRounds)
            ?? throw new EsignException(EsignError.Conflict, "esign.sign.no_active_round",
                "Phiên ký hiện không có Lượt ký nào đang mở.");

        EnsureCurrentDirectorSigner(activeRound, currentUser, "esign.sign.forbidden_not_designated_signer",
            "Chỉ thành viên Ban Giám đốc được chỉ định ở Lượt ký hiện tại mới được phép ký.");

        if (!document.IsApprovedForSigning || document.IsRevoked)
        {
            throw new EsignException(EsignError.Conflict, "esign.sign.document_not_signable",
                "Hồ sơ không còn ở trạng thái hợp lệ để thực hiện ký điện tử.");
        }

        if (string.IsNullOrWhiteSpace(snapshot.ExternalTransactionId))
        {
            throw new EsignException(EsignError.Conflict, "esign.sign.transaction_missing",
                "Phiên ký chưa có mã giao dịch từ Dịch vụ ký điện tử.");
        }

        if (request.HasReviewedDocument != true)
        {
            throw new EsignException(EsignError.Invalid, "esign.sign.review_required",
                "Vui lòng xem lại toàn bộ nội dung văn bản PDF trước khi xác nhận ký.");
        }

        var clientHash = request.DocumentHash?.Trim();
        if (string.IsNullOrWhiteSpace(clientHash))
        {
            throw new EsignException(EsignError.Invalid, "esign.sign.hash_required",
                "Thiếu mã băm văn bản PDF đã xem để đối chiếu trước khi ký.");
        }

        if (request.DocumentVersion.HasValue && request.DocumentVersion.Value != document.ContentVersion)
        {
            throw new EsignException(EsignError.Conflict, "esign.sign.version_mismatch",
                "Phiên bản nội dung Hồ sơ đã thay đổi. Vui lòng tải lại trước khi ký.");
        }

        var signatureMethod = ValidateSignatureInput(request.SignatureMethod, request.SignatureImageDataUrl);

        // Kiểm chứng toàn vẹn bản PDF trên đĩa khớp với mã băm lúc gửi ký và mã băm người ký vừa xem (UC-17 bước 4).
        await using (var pdfStream = storage.OpenRead(snapshot.PdfFilePath)
            ?? throw new EsignException(EsignError.Conflict, "esign.sign.pdf_missing",
                "Không tìm thấy tệp PDF của Phiên ký."))
        {
            await EnsureValidPdfHeaderAsync(pdfStream, "esign.sign.invalid_pdf", cancellationToken);
            pdfStream.Position = 0;
            var diskHash = Convert.ToHexStringLower(await SHA256.HashDataAsync(pdfStream, cancellationToken));
            if (string.IsNullOrWhiteSpace(snapshot.PdfHash)
                || !HashMatches(snapshot.PdfHash, diskHash)
                || !HashMatches(snapshot.PdfHash, clientHash))
            {
                throw new EsignException(EsignError.Conflict, "esign.sign.hash_mismatch",
                    "Mã băm văn bản PDF không khớp với bản đã gửi ký. Vui lòng tải lại Phiên ký.");
            }
        }

        if (!provider.Enabled)
        {
            throw new EsignException(EsignError.Conflict, "esign.provider.disabled",
                "Dịch vụ ký điện tử chưa được bật.");
        }

        var signingUrl = await provider.CreateSigningUrlAsync(
            new EsignRoundSignRequest(
                SessionId: snapshot.Id,
                ExternalTransactionId: snapshot.ExternalTransactionId,
                PdfHash: snapshot.PdfHash,
                RoundOrder: activeRound.Order,
                SignerName: activeRound.SignerName,
                SignerEmail: activeRound.SignerEmail,
                SignatureMethod: signatureMethod,
                RequestBaseUri: requestBaseUri),
            cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var lockedSession = await LoadForUpdateAsync(sessionId, cancellationToken);
        if (lockedSession.Status != EsignSessionStatuses.Signing ||
            string.IsNullOrWhiteSpace(lockedSession.ExternalTransactionId))
        {
            throw new EsignException(EsignError.Conflict, "esign.sign.session_changed",
                "Trạng thái Phiên ký đã thay đổi. Vui lòng tải lại Phiên ký.");
        }

        var lockedRounds = ReadRounds(lockedSession);
        var lockedActiveRound = FindActiveRound(lockedRounds)
            ?? throw new EsignException(EsignError.Conflict, "esign.sign.no_active_round",
                "Phiên ký hiện không có Lượt ký nào đang mở.");
        EnsureCurrentDirectorSigner(lockedActiveRound, currentUser, "esign.sign.forbidden_not_designated_signer",
            "Chỉ thành viên Ban Giám đốc được chỉ định ở Lượt ký hiện tại mới được phép ký.");

        var alreadyLoggedSameKey = normalizedKey is not null
            && await db.Set<SystemAuditLog>().AsNoTracking().AnyAsync(
                log => log.EntityType == nameof(EsignSession)
                    && log.EntityId == lockedSession.Id
                    && log.UserId == currentUser.Id
                    && log.Action == "InitiateElectronicSigning"
                    && log.Note == normalizedKey,
                cancellationToken);

        if (!alreadyLoggedSameKey)
        {
            var now = clock.GetUtcNow();
            db.Set<SystemAuditLog>().Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = currentUser.Id,
                Action = "InitiateElectronicSigning",
                EntityType = nameof(EsignSession),
                EntityId = lockedSession.Id,
                EntityCode = document.Code,
                StatusBefore = lockedSession.Status,
                StatusAfter = lockedSession.Status,
                Note = normalizedKey,
                ChangesJson = JsonSerializer.Serialize(new
                {
                    roundOrder = lockedActiveRound.Order,
                    signatureMethod,
                    pdfHash = lockedSession.PdfHash,
                }, JsonOptions),
                CreatedAt = now,
            });

            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return new InitiateDirectorSignResponse(
            SessionId: lockedSession.Id,
            RoundOrder: lockedActiveRound.Order,
            ExternalTransactionId: lockedSession.ExternalTransactionId,
            Status: lockedSession.Status,
            AwaitingCallback: true,
            SigningUrl: signingUrl);
    }

    public async Task<SigningSessionDetailDto> DeclineDirectorSignAsync(
        Guid sessionId,
        DeclineDirectorSignRequest request,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var trimmedReason = ValidateRequiredReason(request?.Reason, "esign.decline");
        var normalizedKey = NormalizeOptionalIdempotencyKey(idempotencyKey);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var session = await LoadForUpdateAsync(sessionId, cancellationToken);
        var (handler, document) = await LoadDocumentAsync(session, cancellationToken);
        var rounds = ReadRounds(session);

        // Chống gửi trùng khi người ký bấm xác nhận từ chối nhiều lần với cùng Idempotency-Key.
        if (session.Status == EsignSessionStatuses.Cancelled && normalizedKey is not null)
        {
            var replayed = await HasMatchingAuditKeyAsync(
                session.Id,
                currentUser.Id,
                "DeclineElectronicSigning",
                normalizedKey,
                cancellationToken);
            if (replayed)
            {
                await transaction.CommitAsync(cancellationToken);
                return await GetSessionAsync(sessionId, cancellationToken);
            }
        }

        if (session.Status != EsignSessionStatuses.Signing)
        {
            EnsureCanViewSession(document, handler, rounds, currentUser);
            throw new EsignException(EsignError.Conflict, "esign.decline.session_not_signing",
                "Chỉ có thể từ chối ký khi Phiên ký đang ở trạng thái Đang ký.");
        }

        var activeRound = FindActiveRound(rounds)
            ?? throw new EsignException(EsignError.Conflict, "esign.decline.no_active_round",
                "Phiên ký hiện không có Lượt ký nào đang mở.");

        EnsureCurrentDirectorSigner(activeRound, currentUser, "esign.decline.forbidden_not_designated_signer",
            "Chỉ thành viên Ban Giám đốc được chỉ định ở Lượt ký hiện tại mới được từ chối ký.");

        var now = clock.GetUtcNow();
        var previousStatus = session.Status;

        for (var i = 0; i < rounds.Count; i++)
        {
            var round = rounds[i];
            if (round.Order == activeRound.Order)
            {
                rounds[i] = round with
                {
                    Status = EsignSignRoundStatuses.Declined,
                    SignedAt = null,
                    Note = trimmedReason,
                };
            }
            else if (round.Status == EsignSignRoundStatuses.Pending)
            {
                rounds[i] = round with { Status = EsignSignRoundStatuses.Cancelled };
            }
        }

        session.Status = EsignSessionStatuses.Cancelled;
        session.FailureReason = trimmedReason;
        session.SignRounds = JsonSerializer.Serialize(rounds, JsonOptions);
        session.UpdatedAt = now;

        // UC-17 A3 & ADR 0015: Bảng thanh toán chuyển Yêu cầu sửa trong cùng transaction; Hợp đồng/Phụ lục giữ nguyên kết quả duyệt.
        await handler.OnSigningStoppedAsync(session.DocumentId, currentUser.Id, trimmedReason, now, cancellationToken);

        db.Set<SystemAuditLog>().Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = currentUser.Id,
            Action = "DeclineElectronicSigning",
            EntityType = nameof(EsignSession),
            EntityId = session.Id,
            EntityCode = document.Code,
            StatusBefore = previousStatus,
            StatusAfter = session.Status,
            Note = trimmedReason,
            ChangesJson = JsonSerializer.Serialize(new
            {
                roundOrder = activeRound.Order,
                reason = trimmedReason,
                idempotencyKey = normalizedKey,
            }, JsonOptions),
            CreatedAt = now,
        });

        if (!string.IsNullOrWhiteSpace(session.ExternalTransactionId))
        {
            db.Set<OutboxEvent>().Add(new OutboxEvent
            {
                Id = Guid.NewGuid(),
                EventType = EsignOutboxEventTypes.CancelTransaction,
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = session.Id,
                Payload = JsonSerializer.Serialize(new
                {
                    sessionId = session.Id,
                    externalTransactionId = session.ExternalTransactionId,
                    reason = trimmedReason,
                    idempotencyKey = $"decline-cancel-{session.Id:N}",
                }, JsonOptions),
                CreatedAt = now,
            });
        }

        db.Set<OutboxEvent>().Add(new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = EsignOutboxEventTypes.SendNotification,
            RelatedEntityType = nameof(EsignSession),
            RelatedEntityId = session.Id,
            Payload = JsonSerializer.Serialize(new
            {
                sessionId = session.Id,
                session.DocumentType,
                session.DocumentId,
                purpose = "SigningDeclined",
                roundOrder = activeRound.Order,
                reason = trimmedReason,
                recipientUserId = document.OwnerId,
                session.Status,
            }, JsonOptions),
            CreatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetSessionAsync(sessionId, cancellationToken);
    }

    public async Task<SigningSessionDetailDto> CancelSessionAsync(
        Guid sessionId,
        CancelSigningSessionRequest request,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var trimmedReason = ValidateRequiredReason(request?.Reason, "esign.cancel");
        var normalizedKey = NormalizeOptionalIdempotencyKey(idempotencyKey);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var session = await LoadForUpdateAsync(sessionId, cancellationToken);
        var (handler, document) = await LoadDocumentAsync(session, cancellationToken);

        if (!handler.CanManageSigning(document, currentUser))
        {
            throw new EsignException(EsignError.Forbidden, "esign.cancel.forbidden_not_owner",
                "Chỉ Người phụ trách Hồ sơ mới được hủy Phiên ký.");
        }

        if (session.Status == EsignSessionStatuses.Cancelled && normalizedKey is not null)
        {
            var replayed = await HasMatchingAuditKeyAsync(
                session.Id,
                currentUser.Id,
                "CancelElectronicSigningSession",
                normalizedKey,
                cancellationToken);
            if (replayed)
            {
                await transaction.CommitAsync(cancellationToken);
                return await GetSessionAsync(sessionId, cancellationToken);
            }
        }

        if (session.Status == EsignSessionStatuses.Signed)
        {
            throw AlreadySignedConflict("esign.cancel.already_signed", handler, "hủy");
        }

        if (!EsignSessionStatuses.ActiveStatuses.Contains(session.Status))
        {
            throw new EsignException(EsignError.Conflict, "esign.cancel.session_not_active",
                "Chỉ có thể hủy Phiên ký đang ở trạng thái Chờ gửi ký hoặc Đang ký.");
        }

        var now = clock.GetUtcNow();
        var previousStatus = session.Status;
        var rounds = ReadRounds(session);
        var activeRoundOrder = FindActiveRound(rounds)?.Order ?? rounds.FirstOrDefault()?.Order ?? 1;

        for (var i = 0; i < rounds.Count; i++)
        {
            var round = rounds[i];
            if (round.Status is EsignSignRoundStatuses.InProgress or EsignSignRoundStatuses.Pending)
            {
                rounds[i] = round with
                {
                    Status = EsignSignRoundStatuses.Cancelled,
                    Note = round.Status == EsignSignRoundStatuses.InProgress ? trimmedReason : round.Note,
                };
            }
        }

        session.Status = EsignSessionStatuses.Cancelled;
        session.FailureReason = trimmedReason;
        session.SignRounds = JsonSerializer.Serialize(rounds, JsonOptions);
        session.UpdatedAt = now;

        await handler.OnSigningStoppedAsync(session.DocumentId, currentUser.Id, trimmedReason, now, cancellationToken);

        // Nếu hủy khi phiên còn Chờ gửi ký, đánh dấu các sự kiện tạo giao dịch chưa chạy để worker không đẩy nữa.
        if (previousStatus == EsignSessionStatuses.PendingSend)
        {
            var pendingCreateEvents = await db.Set<OutboxEvent>()
                .Where(evt => evt.RelatedEntityType == nameof(EsignSession)
                    && evt.RelatedEntityId == session.Id
                    && evt.EventType == EsignOutboxEventTypes.CreateTransaction
                    && evt.Status == OutboxEventStatuses.Pending)
                .ToListAsync(cancellationToken);

            foreach (var pendingEvent in pendingCreateEvents)
            {
                pendingEvent.Status = OutboxEventStatuses.Processed;
                pendingEvent.LastAttemptAt = now;
            }
        }
        else if (!string.IsNullOrWhiteSpace(session.ExternalTransactionId))
        {
            // Đồng bộ hủy giao dịch trên Dịch vụ ký điện tử qua Outbox trong cùng transaction với FOR UPDATE (UC-18 bước 4, ADR 0015).
            db.Set<OutboxEvent>().Add(new OutboxEvent
            {
                Id = Guid.NewGuid(),
                EventType = EsignOutboxEventTypes.CancelTransaction,
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = session.Id,
                Payload = JsonSerializer.Serialize(new
                {
                    sessionId = session.Id,
                    externalTransactionId = session.ExternalTransactionId,
                    reason = trimmedReason,
                    idempotencyKey = normalizedKey ?? $"cancel-session-{session.Id:N}",
                }, JsonOptions),
                CreatedAt = now,
            });
        }

        db.Set<SystemAuditLog>().Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = currentUser.Id,
            Action = "CancelElectronicSigningSession",
            EntityType = nameof(EsignSession),
            EntityId = session.Id,
            EntityCode = document.Code,
            StatusBefore = previousStatus,
            StatusAfter = session.Status,
            Note = trimmedReason,
            ChangesJson = JsonSerializer.Serialize(new
            {
                reason = trimmedReason,
                externalTransactionId = session.ExternalTransactionId,
                idempotencyKey = normalizedKey,
            }, JsonOptions),
            CreatedAt = now,
        });

        db.Set<OutboxEvent>().Add(new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = EsignOutboxEventTypes.SendNotification,
            RelatedEntityType = nameof(EsignSession),
            RelatedEntityId = session.Id,
            Payload = JsonSerializer.Serialize(new
            {
                sessionId = session.Id,
                session.DocumentType,
                session.DocumentId,
                purpose = "SigningSessionCancelled",
                roundOrder = activeRoundOrder,
                reason = trimmedReason,
                session.Status,
            }, JsonOptions),
            CreatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetSessionAsync(sessionId, cancellationToken);
    }

    public async Task<ResendSigningSessionResponse> ResendSessionAsync(
        Guid sessionId,
        ResendSigningSessionRequest? request,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var snapshot = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();

        var (handler, initialDoc) = await LoadDocumentAsync(snapshot, cancellationToken);
        if (!handler.CanManageSigning(initialDoc, currentUser))
        {
            throw new EsignException(EsignError.Forbidden, "esign.resend.forbidden_not_owner",
                "Chỉ Người phụ trách Hồ sơ mới được gửi lại Phiên ký.");
        }

        var trimmedNote = request?.Note?.Trim();
        if (trimmedNote is { Length: > MaxReasonLength })
        {
            throw new EsignException(EsignError.Invalid, "esign.resend.note_too_long",
                $"Ghi chú gửi lại không được vượt quá {MaxReasonLength} ký tự.");
        }

        var providedKey = NormalizeOptionalIdempotencyKey(idempotencyKey);
        var effectiveIdempotencyKey = providedKey ?? Guid.NewGuid().ToString("N");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Khóa dòng Hồ sơ trước rồi khóa Phiên ký cũ để tuần tự hóa mọi yêu cầu gửi lại trên cùng Hồ sơ.
        await handler.LockDocumentAsync(snapshot.DocumentId, cancellationToken);
        var previousSession = await LoadForUpdateAsync(sessionId, cancellationToken);
        var document = await handler.GetDocumentAsync(previousSession.DocumentId, cancellationToken)
            ?? throw DocumentNotFound();

        if (!handler.CanManageSigning(document, currentUser))
        {
            throw new EsignException(EsignError.Forbidden, "esign.resend.forbidden_not_owner",
                "Chỉ Người phụ trách Hồ sơ mới được gửi lại Phiên ký.");
        }

        // UC-18 A7 (Double submit): Kiểm tra yêu cầu gửi lại trùng Idempotency-Key.
        if (providedKey is not null)
        {
            var existingByKey = await db.Set<EsignSession>().AsNoTracking()
                .Where(item => item.CreatedBy == currentUser.Id && item.IdempotencyKey == providedKey)
                .OrderByDescending(item => item.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (existingByKey is not null)
            {
                if (existingByKey.PreviousSessionId != previousSession.Id
                    || existingByKey.DocumentType != previousSession.DocumentType
                    || existingByKey.DocumentId != previousSession.DocumentId)
                {
                    throw new EsignException(EsignError.Conflict, "esign.resend.idempotency_key_reused",
                        "Khóa chống gửi trùng (Idempotency-Key) đã được sử dụng cho một Phiên ký khác.");
                }

                await transaction.CommitAsync(cancellationToken);
                var existingDto = await GetSessionAsync(existingByKey.Id, cancellationToken);
                return new ResendSigningSessionResponse(existingDto, previousSession.Id, Duplicate: true);
            }
        }

        // UC-18 A3.3: Phiên ký đã Ký thành công không được hủy hoặc gửi lại.
        if (previousSession.Status == EsignSessionStatuses.Signed)
        {
            throw AlreadySignedConflict("esign.resend.already_signed", handler, "gửi lại");
        }

        // Cũng chặn nếu Hồ sơ đã có một Phiên ký khác Ký thành công.
        var anySignedSession = await db.Set<EsignSession>().AsNoTracking().AnyAsync(
            item => item.DocumentType == previousSession.DocumentType
                && item.DocumentId == previousSession.DocumentId
                && item.Status == EsignSessionStatuses.Signed,
            cancellationToken);
        if (anySignedSession)
        {
            throw AlreadySignedConflict("esign.resend.already_signed", handler, "gửi lại");
        }

        // UC-18 A6: Kiểm tra trạng thái đặc biệt từ module sở hữu (ví dụ Bảng thanh toán Yêu cầu sửa).
        if (handler.GetResendBlockReason(document) is { } resendBlock)
        {
            throw new EsignException(EsignError.Conflict, resendBlock.Code, resendBlock.Message);
        }

        if (!document.IsApprovedForSigning || document.IsRevoked)
        {
            throw new EsignException(EsignError.Conflict, "esign.resend.document_not_approved",
                "Hồ sơ không còn ở trạng thái đã phê duyệt hợp lệ để gửi lại Phiên ký.");
        }

        // UC-18 bước 6 & ADR 0015: Mỗi Hồ sơ tối đa 1 Phiên ký đang hoạt động (Chờ gửi ký hoặc Đang ký).
        var activeSessionId = await db.Set<EsignSession>().AsNoTracking()
            .Where(item => item.DocumentType == previousSession.DocumentType
                && item.DocumentId == previousSession.DocumentId
                && EsignSessionStatuses.ActiveStatuses.Contains(item.Status))
            .Select(item => (Guid?)item.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (activeSessionId.HasValue)
        {
            throw new EsignException(EsignError.Conflict, "esign.resend.active_session_exists",
                $"Hồ sơ đang có Phiên ký đang hoạt động ({activeSessionId.Value}). Vui lòng hủy phiên hiện tại trước khi gửi lại.");
        }

        if (previousSession.Status is not (EsignSessionStatuses.Failed or EsignSessionStatuses.Cancelled))
        {
            throw new EsignException(EsignError.Conflict, "esign.resend.invalid_previous_status",
                "Chỉ có thể gửi lại từ Phiên ký đã Ký thất bại hoặc Hủy ký.");
        }

        var previousRounds = ReadRounds(previousSession);
        var (newRounds, signersChanged) = await BuildResendRoundsAsync(previousRounds, request?.SignRounds, cancellationToken);

        var (pdfStream, verifiedHash) = await OpenAndVerifyPdfStreamAsync(
            previousSession.PdfFilePath,
            previousSession.PdfHash,
            cancellationToken);
        await pdfStream.DisposeAsync();

        var now = clock.GetUtcNow();
        var newSession = new EsignSession
        {
            Id = Guid.NewGuid(),
            DocumentType = previousSession.DocumentType,
            DocumentId = previousSession.DocumentId,
            PdfFilePath = previousSession.PdfFilePath,
            PdfHash = verifiedHash,
            ExternalTransactionId = null,
            IdempotencyKey = effectiveIdempotencyKey,
            Status = EsignSessionStatuses.PendingSend,
            FailureReason = null,
            RetryCount = 0,
            PreviousSessionId = previousSession.Id,
            SignRounds = JsonSerializer.Serialize(newRounds, JsonOptions),
            CreatedBy = currentUser.Id,
            CreatedAt = now,
            UpdatedAt = null,
        };

        db.Set<EsignSession>().Add(newSession);

        db.Set<OutboxEvent>().Add(new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = EsignOutboxEventTypes.CreateTransaction,
            RelatedEntityType = nameof(EsignSession),
            RelatedEntityId = newSession.Id,
            Status = OutboxEventStatuses.Pending,
            Payload = JsonSerializer.Serialize(new
            {
                sessionId = newSession.Id,
                documentType = newSession.DocumentType,
                documentId = newSession.DocumentId,
                previousSessionId = previousSession.Id,
                idempotencyKey = newSession.Id.ToString(),
            }, JsonOptions),
            CreatedAt = now,
        });

        db.Set<SystemAuditLog>().Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = currentUser.Id,
            Action = "ResendElectronicSigningSession",
            EntityType = nameof(EsignSession),
            EntityId = newSession.Id,
            EntityCode = document.Code,
            StatusBefore = previousSession.Status,
            StatusAfter = newSession.Status,
            Note = string.IsNullOrWhiteSpace(trimmedNote) ? null : trimmedNote,
            ChangesJson = JsonSerializer.Serialize(new
            {
                previousSessionId = previousSession.Id,
                signersChanged,
                signRounds = newRounds.Select(round => new
                {
                    round.Order,
                    round.Party,
                    round.SignerUserId,
                    round.SignerName,
                    round.SignerEmail,
                }),
            }, JsonOptions),
            CreatedAt = now,
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();

            if (providedKey is not null)
            {
                var winner = await db.Set<EsignSession>().AsNoTracking()
                    .Where(item => item.CreatedBy == currentUser.Id && item.IdempotencyKey == providedKey)
                    .OrderByDescending(item => item.CreatedAt)
                    .FirstOrDefaultAsync(cancellationToken);
                if (winner is not null && winner.PreviousSessionId == previousSession.Id)
                {
                    var winnerDto = await GetSessionAsync(winner.Id, cancellationToken);
                    return new ResendSigningSessionResponse(winnerDto, previousSession.Id, Duplicate: true);
                }
            }

            throw new EsignException(EsignError.Conflict, "esign.resend.active_session_exists",
                "Hồ sơ đã có Phiên ký đang hoạt động. Không thể tạo thêm Phiên ký trùng.");
        }

        var createdDto = await GetSessionAsync(newSession.Id, cancellationToken);
        return new ResendSigningSessionResponse(createdDto, previousSession.Id, Duplicate: false);
    }

    private async Task<(List<EsignSignRoundItem> Rounds, bool SignersChanged)> BuildResendRoundsAsync(
        IReadOnlyList<EsignSignRoundItem> previousRounds,
        IReadOnlyList<ResendSignerRoundInput>? requestedRounds,
        CancellationToken cancellationToken)
    {
        if (previousRounds.Count == 0 && (requestedRounds is null || requestedRounds.Count == 0))
        {
            throw new EsignException(EsignError.Invalid, "esign.resend.rounds_required",
                "Danh sách Lượt ký không được để trống.");
        }

        var orderedPrevious = previousRounds.OrderBy(item => item.Order).ToList();
        List<ResendSignerRoundInput> effectiveInputs;

        if (requestedRounds is null || requestedRounds.Count == 0)
        {
            effectiveInputs = orderedPrevious
                .Select(round => new ResendSignerRoundInput(
                    Order: round.Order,
                    Party: round.Party,
                    SignerUserId: round.SignerUserId,
                    SignerName: round.SignerName,
                    SignerEmail: round.SignerEmail))
                .ToList();
        }
        else
        {
            if (requestedRounds.Any(item => item.Order <= 0) ||
                requestedRounds.Select(item => item.Order).Distinct().Count() != requestedRounds.Count)
            {
                throw new EsignException(EsignError.Invalid, "esign.resend.invalid_round_order",
                    "Thứ tự các Lượt ký phải là số nguyên dương và không được trùng nhau.");
            }

            if (orderedPrevious.Count > 0)
            {
                var requestedByOrder = requestedRounds.ToDictionary(item => item.Order);
                var unknownRound = requestedRounds.FirstOrDefault(req => orderedPrevious.All(prev => prev.Order != req.Order));
                if (unknownRound is not null)
                {
                    throw new EsignException(EsignError.Invalid, "esign.resend.unknown_round_order",
                        $"Lượt ký thứ {unknownRound.Order} không tồn tại trong cấu hình Phiên ký trước.");
                }

                // Khóa cấu trúc bên ký theo phiên trước (UC-18 bước 5: chỉ cập nhật người ký trên cấu hình Lượt ký sẵn có).
                foreach (var overrideRound in requestedRounds)
                {
                    var prev = orderedPrevious.First(item => item.Order == overrideRound.Order);
                    if (!string.IsNullOrWhiteSpace(overrideRound.Party)
                        && !string.Equals(NormalizeParty(overrideRound.Party), prev.Party, StringComparison.Ordinal))
                    {
                        throw new EsignException(EsignError.Invalid, "esign.resend.party_mismatch",
                            $"Không thể thay đổi bên ký ở Lượt {prev.Order} (cố định là {prev.Party}).");
                    }
                }

                effectiveInputs = orderedPrevious
                    .Select(prev => requestedByOrder.TryGetValue(prev.Order, out var overrideRound)
                        ? new ResendSignerRoundInput(
                            Order: prev.Order,
                            Party: prev.Party,
                            SignerUserId: overrideRound.SignerUserId ?? prev.SignerUserId,
                            SignerName: overrideRound.SignerName ?? prev.SignerName,
                            SignerEmail: overrideRound.SignerEmail ?? prev.SignerEmail)
                        : new ResendSignerRoundInput(
                            Order: prev.Order,
                            Party: prev.Party,
                            SignerUserId: prev.SignerUserId,
                            SignerName: prev.SignerName,
                            SignerEmail: prev.SignerEmail))
                    .ToList();
            }
            else
            {
                effectiveInputs = requestedRounds.OrderBy(item => item.Order).ToList();
            }
        }

        var expectedOrders = Enumerable.Range(1, effectiveInputs.Count);
        if (!effectiveInputs.Select(item => item.Order).SequenceEqual(expectedOrders))
        {
            throw new EsignException(EsignError.Invalid, "esign.resend.non_contiguous_round_order",
                "Thứ tự các Lượt ký phải liên tục bắt đầu từ 1.");
        }

        var result = new List<EsignSignRoundItem>(effectiveInputs.Count);
        foreach (var input in effectiveInputs)
        {
            var prevForOrder = orderedPrevious.FirstOrDefault(item => item.Order == input.Order);
            var party = NormalizeParty(string.IsNullOrWhiteSpace(input.Party) ? prevForOrder?.Party : input.Party);

            if (party == EsignSignerParties.Director)
            {
                var directorId = input.SignerUserId ?? prevForOrder?.SignerUserId;
                if (!directorId.HasValue || directorId.Value == Guid.Empty)
                {
                    throw new EsignException(EsignError.Invalid, "esign.resend.director_required",
                        $"Vui lòng chọn thành viên Ban Giám đốc cho Lượt ký thứ {input.Order}.");
                }

                var director = await (
                    from user in db.Set<User>().AsNoTracking()
                    join role in db.Set<Role>().AsNoTracking() on user.RoleId equals role.Id
                    where user.Id == directorId.Value
                    select new { user.Id, user.FullName, user.Email, user.Status, RoleCode = role.Code, role.Permissions })
                    .SingleOrDefaultAsync(cancellationToken);

                if (director is null || !string.Equals(director.Status, "Active", StringComparison.OrdinalIgnoreCase))
                {
                    throw new EsignException(EsignError.Invalid, "esign.resend.director_inactive",
                        "Người ký Ban Giám đốc được chọn không tồn tại hoặc không còn ở trạng thái Đang hoạt động.");
                }

                var isDirectorRole = string.Equals(director.RoleCode, RoleCodes.GiamDoc, StringComparison.Ordinal);
                var hasApprovePermission = (director.Permissions ?? [])
                    .Contains(Permissions.ApprovalApprove, StringComparer.Ordinal);
                if (!isDirectorRole || !hasApprovePermission)
                {
                    throw new EsignException(EsignError.Invalid, "esign.resend.invalid_director_signer",
                        "Người ký nội bộ được chọn không thuộc Ban Giám đốc hoặc không có thẩm quyền ký đại diện.");
                }

                result.Add(new EsignSignRoundItem(
                    Order: input.Order,
                    Party: EsignSignerParties.Director,
                    SignerName: director.FullName,
                    SignerEmail: director.Email,
                    SignerUserId: director.Id,
                    Status: EsignSignRoundStatuses.Pending,
                    SignedAt: null,
                    Note: null,
                    CallbackEventId: null));
            }
            else if (party == EsignSignerParties.Customer)
            {
                var name = (input.SignerName ?? prevForOrder?.SignerName)?.Trim();
                var email = (input.SignerEmail ?? prevForOrder?.SignerEmail)?.Trim();

                if (string.IsNullOrWhiteSpace(name) || name.Length > MaxSignerNameLength)
                {
                    throw new EsignException(EsignError.Invalid, "esign.resend.invalid_customer_name",
                        $"Họ tên người ký phía Khách hàng ở Lượt {input.Order} không được để trống và tối đa {MaxSignerNameLength} ký tự.");
                }

                if (!IsValidEmail(email))
                {
                    throw new EsignException(EsignError.Invalid, "esign.resend.invalid_customer_email",
                        $"Email người ký phía Khách hàng ở Lượt {input.Order} không hợp lệ.");
                }

                result.Add(new EsignSignRoundItem(
                    Order: input.Order,
                    Party: EsignSignerParties.Customer,
                    SignerName: name,
                    SignerEmail: email!,
                    SignerUserId: null,
                    Status: EsignSignRoundStatuses.Pending,
                    SignedAt: null,
                    Note: null,
                    CallbackEventId: null));
            }
            else
            {
                throw new EsignException(EsignError.Invalid, "esign.resend.invalid_party",
                    $"Bên ký '{input.Party}' không hợp lệ. Chỉ chấp nhận Director hoặc Customer.");
            }
        }

        var signersChanged = orderedPrevious.Count != result.Count
            || orderedPrevious.Zip(result).Any(pair =>
                pair.First.Order != pair.Second.Order
                || !string.Equals(pair.First.Party, pair.Second.Party, StringComparison.Ordinal)
                || pair.First.SignerUserId != pair.Second.SignerUserId
                || !string.Equals(pair.First.SignerName, pair.Second.SignerName, StringComparison.Ordinal)
                || !string.Equals(pair.First.SignerEmail, pair.Second.SignerEmail, StringComparison.OrdinalIgnoreCase));

        return (result, signersChanged);
    }

    private SigningSessionDetailDto BuildDetailDto(
        EsignSession session,
        SigningDocumentInfo document,
        ISigningDocumentHandler handler,
        bool hasActiveSessionForDocument,
        IReadOnlyDictionary<Guid, string?> userTitles,
        IReadOnlyList<DirectorCandidateDto> candidateDirectors)
    {
        var rounds = ReadRounds(session).OrderBy(item => item.Order).ToList();
        var activeRound = FindActiveRound(rounds);
        var isRevoked = document.IsRevoked && session.Status != EsignSessionStatuses.Signed;

        var canSign = session.Status == EsignSessionStatuses.Signing
            && document.IsApprovedForSigning
            && !isRevoked
            && activeRound is not null
            && IsCurrentDirectorSigner(activeRound, currentUser);

        var isOwner = handler.CanManageSigning(document, currentUser);
        var canCancel = isOwner && EsignSessionStatuses.ActiveStatuses.Contains(session.Status);
        var canResend = isOwner
            && session.Status is EsignSessionStatuses.Failed or EsignSessionStatuses.Cancelled
            && document.IsApprovedForSigning
            && !document.IsRevoked
            && !hasActiveSessionForDocument;

        var completedAtUtc = session.Status == EsignSessionStatuses.Signed
            ? rounds.Where(item => item.SignedAt.HasValue).Select(item => item.SignedAt).Max() ?? session.UpdatedAt
            : null;

        return new SigningSessionDetailDto(
            Id: session.Id,
            Code: FormatSessionCode(session),
            ProviderTransactionId: session.ExternalTransactionId,
            DocumentType: document.DocumentType,
            DocumentTypeName: document.DocumentTypeName,
            DocumentId: document.DocumentId,
            DocumentCode: document.Code,
            DocumentName: document.Name,
            DocumentStatus: document.Status,
            DocumentVersion: document.ContentVersion,
            CustomerName: document.CustomerName,
            Status: session.Status,
            PdfFileName: ExtractPdfFileName(session.PdfFilePath, document.Code),
            PdfHash: session.PdfHash,
            CreatedAtUtc: session.CreatedAt,
            UpdatedAtUtc: session.UpdatedAt,
            CompletedAtUtc: completedAtUtc,
            FailureReason: session.FailureReason,
            PreviousSessionId: session.PreviousSessionId,
            IsVersionStale: false,
            IsDocumentRevoked: isRevoked,
            CanSign: canSign,
            CanDecline: canSign,
            CanCancel: canCancel,
            CanResend: canResend,
            SignRounds: rounds.Select(item => MapRoundDto(item, userTitles)).ToList(),
            CandidateDirectors: candidateDirectors);
    }

    private static SigningSessionSummaryDto BuildSummaryDto(
        EsignSession session,
        string documentCode,
        IReadOnlyDictionary<Guid, string?> userTitles)
    {
        var rounds = ReadRounds(session).OrderBy(item => item.Order).ToList();
        return new SigningSessionSummaryDto(
            Id: session.Id,
            Code: FormatSessionCode(session),
            Status: session.Status,
            ProviderTransactionId: session.ExternalTransactionId,
            PdfFileName: ExtractPdfFileName(session.PdfFilePath, documentCode),
            PdfHash: session.PdfHash,
            FailureReason: session.FailureReason,
            PreviousSessionId: session.PreviousSessionId,
            SignRounds: rounds.Select(item => MapRoundDto(item, userTitles)).ToList(),
            CreatedBy: session.CreatedBy,
            CreatedAtUtc: session.CreatedAt,
            UpdatedAtUtc: session.UpdatedAt);
    }

    private static SigningRoundDto MapRoundDto(
        EsignSignRoundItem round,
        IReadOnlyDictionary<Guid, string?> userTitles)
    {
        var partyLabel = round.Party == EsignSignerParties.Customer
            ? "Đại diện Khách hàng"
            : "Ban Giám đốc";

        var title = round.SignerUserId.HasValue && userTitles.TryGetValue(round.SignerUserId.Value, out var jobTitle)
            ? jobTitle
            : null;

        return new SigningRoundDto(
            Id: $"round-{round.Order}",
            OrderNo: round.Order,
            Order: round.Order,
            Party: round.Party,
            PartyLabel: partyLabel,
            SignerUserId: round.SignerUserId,
            SignerName: round.SignerName,
            SignerEmail: round.SignerEmail,
            SignerTitle: title,
            Status: round.Status,
            SignedAtUtc: round.SignedAt,
            Reason: round.Note,
            SignatureProviderRef: round.CallbackEventId);
    }

    private async Task<Dictionary<Guid, string?>> LoadUserJobTitlesAsync(
        IEnumerable<Guid> userIds,
        CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        return await db.Set<User>().AsNoTracking()
            .Where(user => ids.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.JobTitle, cancellationToken);
    }

    private async Task<IReadOnlyList<DirectorCandidateDto>> LoadCandidateDirectorsAsync(CancellationToken cancellationToken)
    {
        var activeUsers = await (
            from user in db.Set<User>().AsNoTracking()
            join role in db.Set<Role>().AsNoTracking() on user.RoleId equals role.Id
            where user.Status == "Active" && role.Code == RoleCodes.GiamDoc
            orderby user.FullName
            select new { user.Id, user.FullName, user.Email, user.JobTitle, role.Permissions })
            .ToListAsync(cancellationToken);

        return activeUsers
            .Where(item => (item.Permissions ?? []).Contains(Permissions.ApprovalApprove, StringComparer.Ordinal))
            .Select(item => new DirectorCandidateDto(item.Id, item.FullName, item.Email, item.JobTitle))
            .ToList();
    }

    private async Task<(Stream Stream, string VerifiedHash)> OpenAndVerifyPdfStreamAsync(
        string pdfFilePath,
        string expectedHash,
        CancellationToken cancellationToken)
    {
        var stream = storage.OpenRead(pdfFilePath)
            ?? throw new EsignException(EsignError.Conflict, "esign.pdf.missing",
                "Không tìm thấy tệp PDF của Phiên ký trên kho lưu trữ.");

        try
        {
            await EnsureValidPdfHeaderAsync(stream, "esign.pdf.invalid_format", cancellationToken);
            stream.Position = 0;
            var actualHash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
            if (!string.IsNullOrWhiteSpace(expectedHash) && !HashMatches(expectedHash, actualHash))
            {
                throw new EsignException(EsignError.Conflict, "esign.pdf.hash_mismatch",
                    "Mã băm tệp PDF trên kho lưu trữ không khớp với Phiên ký đã lưu.");
            }

            stream.Position = 0;
            return (stream, actualHash);
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    private static async Task EnsureValidPdfHeaderAsync(Stream stream, string errorCode, CancellationToken cancellationToken)
    {
        var header = new byte[5];
        if (await stream.ReadAtLeastAsync(header, header.Length, false, cancellationToken) != header.Length
            || !header.AsSpan().SequenceEqual("%PDF-"u8))
        {
            throw new EsignException(EsignError.Conflict, errorCode, "Tệp lưu trữ của Phiên ký không phải định dạng PDF hợp lệ.");
        }
    }

    private async Task<(ISigningDocumentHandler Handler, SigningDocumentInfo Document)> LoadDocumentAsync(
        EsignSession session,
        CancellationToken cancellationToken)
    {
        var handler = FindHandler(session.DocumentType)
            ?? throw new EsignException(EsignError.NotFound, "esign.document.unsupported_type",
                "Không tìm thấy bộ xử lý Hồ sơ cho Phiên ký này.");

        var document = await handler.GetDocumentAsync(session.DocumentId, cancellationToken)
            ?? throw DocumentNotFound();

        return (handler, document);
    }

    private ISigningDocumentHandler? FindHandler(string documentType) =>
        documentHandlers.FirstOrDefault(item =>
            string.Equals(item.DocumentType, documentType, StringComparison.OrdinalIgnoreCase));

    private async Task<EsignSession> LoadForUpdateAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM esign_sessions WHERE id = {sessionId} FOR UPDATE",
            cancellationToken);

        return await db.Set<EsignSession>()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();
    }

    private async Task<bool> HasMatchingAuditKeyAsync(
        Guid sessionId,
        Guid userId,
        string action,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var logs = await db.Set<SystemAuditLog>().AsNoTracking()
            .Where(log => log.EntityType == nameof(EsignSession)
                && log.EntityId == sessionId
                && log.UserId == userId
                && log.Action == action
                && log.ChangesJson != null)
            .Select(log => log.ChangesJson!)
            .ToListAsync(cancellationToken);

        foreach (var json in logs)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("idempotencyKey", out var prop)
                    && string.Equals(prop.GetString(), idempotencyKey, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            catch (JsonException)
            {
                // Ignore malformed historical audit JSON
            }
        }

        return false;
    }

    private static void EnsureCanViewSession(
        SigningDocumentInfo document,
        ISigningDocumentHandler handler,
        IReadOnlyList<EsignSignRoundItem> rounds,
        ICurrentUser user)
    {
        if (handler.CanView(document, user) || rounds.Any(round => IsCurrentInternalSigner(round, user.Id)))
        {
            return;
        }

        throw ForbiddenView();
    }

    private static void EnsureCurrentDirectorSigner(
        EsignSignRoundItem activeRound,
        ICurrentUser user,
        string code,
        string message)
    {
        if (!IsCurrentDirectorSigner(activeRound, user))
        {
            throw new EsignException(EsignError.Forbidden, code, message);
        }
    }

    private static bool IsCurrentDirectorSigner(EsignSignRoundItem activeRound, ICurrentUser user) =>
        string.Equals(activeRound.Party, EsignSignerParties.Director, StringComparison.OrdinalIgnoreCase)
        && activeRound.SignerUserId.HasValue
        && activeRound.SignerUserId.Value == user.Id
        && user.HasPermission(Permissions.ApprovalApprove);

    private static bool IsCurrentInternalSigner(EsignSignRoundItem round, Guid userId) =>
        string.Equals(round.Party, EsignSignerParties.Director, StringComparison.OrdinalIgnoreCase)
        && round.SignerUserId.HasValue
        && round.SignerUserId.Value == userId;

    private static EsignSignRoundItem? FindActiveRound(IReadOnlyList<EsignSignRoundItem> rounds)
    {
        var ordered = rounds.OrderBy(item => item.Order).ToList();
        var active = ordered.FirstOrDefault(item => item.Status == EsignSignRoundStatuses.InProgress);
        if (active is null)
        {
            return null;
        }

        return ordered.Where(item => item.Order < active.Order).All(item => item.Status == EsignSignRoundStatuses.Signed)
            ? active
            : null;
    }

    private static string ValidateRequiredReason(string? reason, string codePrefix)
    {
        var trimmed = reason?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new EsignException(EsignError.Invalid, $"{codePrefix}.reason_required",
                "Vui lòng nhập lý do cụ thể.");
        }

        if (trimmed.Length > MaxReasonLength)
        {
            throw new EsignException(EsignError.Invalid, $"{codePrefix}.reason_too_long",
                $"Lý do không được vượt quá {MaxReasonLength} ký tự.");
        }

        return trimmed;
    }

    private static string ValidateSignatureInput(string? rawMethod, string? signatureImageDataUrl)
    {
        var method = string.IsNullOrWhiteSpace(rawMethod) ? "stamp" : rawMethod.Trim().ToLowerInvariant();
        if (method is not ("stamp" or "drawn"))
        {
            throw new EsignException(EsignError.Invalid, "esign.sign.invalid_signature_method",
                "Hình thức chữ ký không hợp lệ (chỉ hỗ trợ stamp hoặc drawn).");
        }

        if (method == "drawn")
        {
            var dataUrl = signatureImageDataUrl?.Trim();
            if (string.IsNullOrWhiteSpace(dataUrl)
                || !dataUrl.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)
                || dataUrl.Length > MaxDrawnSignatureLength)
            {
                throw new EsignException(EsignError.Invalid, "esign.sign.invalid_signature_image",
                    "Dữ liệu chữ ký tay không hợp lệ hoặc vượt quá dung lượng cho phép.");
            }
        }

        return method;
    }

    private static string? NormalizeOptionalIdempotencyKey(string? idempotencyKey)
    {
        var trimmed = idempotencyKey?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        if (trimmed.Length > MaxIdempotencyKeyLength)
        {
            throw new EsignException(EsignError.Invalid, "esign.idempotency_key_too_long",
                $"Idempotency-Key không được vượt quá {MaxIdempotencyKeyLength} ký tự.");
        }

        return trimmed;
    }

    private static string NormalizeParty(string? rawParty)
    {
        var trimmed = rawParty?.Trim() ?? string.Empty;
        if (string.Equals(trimmed, EsignSignerParties.Director, StringComparison.OrdinalIgnoreCase))
        {
            return EsignSignerParties.Director;
        }

        if (string.Equals(trimmed, EsignSignerParties.Customer, StringComparison.OrdinalIgnoreCase))
        {
            return EsignSignerParties.Customer;
        }

        return trimmed;
    }

    private static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > MaxSignerEmailLength || email.Contains(' '))
        {
            return false;
        }

        try
        {
            var parsed = new MailAddress(email);
            return string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase)
                && parsed.Host.Contains('.');
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static EsignException AlreadySignedConflict(string code, ISigningDocumentHandler handler, string actionVerb) =>
        new(EsignError.Conflict, code,
            $"Phiên ký đã Ký thành công, không thể {actionVerb}. {handler.AlreadySignedGuidance}");

    private static List<EsignSignRoundItem> ReadRounds(EsignSession session) =>
        JsonSerializer.Deserialize<List<EsignSignRoundItem>>(session.SignRounds, JsonOptions) ?? [];

    private static bool HashMatches(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string FormatSessionCode(EsignSession session) =>
        $"KS-{session.CreatedAt.UtcDateTime.Year}-{session.Id.ToString("N")[..8].ToUpperInvariant()}";

    private static string ExtractPdfFileName(string pdfFilePath, string documentCode)
    {
        var name = Path.GetFileName(pdfFilePath);
        return string.IsNullOrWhiteSpace(name) ? $"{documentCode}.pdf" : name;
    }

    private static EsignException SessionNotFound() => new(EsignError.NotFound, "esign.session.not_found",
        "Không tìm thấy Phiên ký điện tử.");

    private static EsignException DocumentNotFound() => new(EsignError.NotFound, "esign.document.not_found",
        "Không tìm thấy Hồ sơ gắn với Phiên ký điện tử.");

    private static EsignException ForbiddenView() => new(EsignError.Forbidden, "esign.session.forbidden_view",
        "Bạn không có quyền truy cập Phiên ký của Hồ sơ này.");
}

internal static class SigningDocumentInfoExtensions
{
    public static string DocumentCodeOrFallback(this SigningDocumentInfo info) =>
        string.IsNullOrWhiteSpace(info.Code) ? info.DocumentId.ToString("D") : info.Code;
}
