using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Signing;

public sealed record CustomerSigningActor(
    bool IsLinkToken,
    Guid? CustomerAccountId,
    Guid? CustomerId,
    string Email,
    string? DisplayName,
    int? TokenRoundOrder = null);

public sealed record CustomerSigningSessionDetailDto(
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
    bool CanRequestResend,
    string? ResendRequestStatus,
    IReadOnlyList<SigningRoundDto> SignRounds);

public sealed record RequestCustomerOtpResponse(
    bool Sent,
    int ExpiresInSeconds,
    int CooldownSeconds,
    string MaskedRecipient,
    string? DevOtpCode = null);

public sealed record SubmitCustomerSignRequest(
    string? DocumentHash,
    int? DocumentVersion = null,
    bool? HasReviewedDocument = null,
    string? OtpCode = null,
    string? SignatureMethod = null,
    string? SignatureImageDataUrl = null);

public sealed record SubmitCustomerSignResponse(
    Guid SessionId,
    int RoundOrder,
    string ExternalTransactionId,
    string Status,
    bool AwaitingCallback,
    string? SigningUrl,
    DateTimeOffset? SignedAtUtc);

public sealed record DeclineCustomerSignRequest(string? Reason);

public sealed record RequestCustomerResendRequest(string? Reason);

public sealed record RequestCustomerResendResponse(
    Guid RequestId,
    string RequestCode,
    Guid SessionId,
    string SessionStatus,
    string Status,
    string Reason,
    DateTimeOffset CreatedAtUtc,
    bool Duplicate);

/// <summary>
/// Nghiệp vụ Phiên ký phía Khách hàng trên Cổng khách hàng hoặc qua liên kết ký an toàn
/// (TASK-68, UC-60, UC-61, PB-61, PB-62, PAY-07, ADR 0015):
/// - Chỉ đúng người ký được chỉ định (qua Tài khoản khách hàng TASK-24.1 hoặc liên kết ký an toàn) mới được ký/từ chối.
/// - Xem lại PDF đúng mã băm SHA-256 trước khi ký; xác thực OTP 6 chữ số rồi ghi nhận chữ ký qua callback EsignService.
/// - Từ chối ký bắt buộc lý do, chuyển Phiên ký sang Hủy ký và giữ nguyên kết quả phê duyệt nội bộ.
/// - Đề nghị gửi lại phiên ký bắt buộc lý do, lưu bản ghi riêng (CustomerRequest) và giữ nguyên kết quả phê duyệt nội bộ.
/// </summary>
public sealed class CustomerSigningService(
    AppDbContext db,
    IAttachmentStorage storage,
    IEsignProvider provider,
    EsignService esignService,
    CustomerSigningOtpStore otpStore,
    IEnumerable<ISigningDocumentHandler> documentHandlers,
    IHostEnvironment environment,
    TimeProvider clock)
{
    public const string SigningResendRequestType = "SigningResend";
    public const string SubmittedRequestStatus = "Submitted";

    private const int MaxReasonLength = 1000;
    private const int MaxIdempotencyKeyLength = 100;
    private const int MaxDrawnSignatureLength = 512_000;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<CustomerSigningSessionDetailDto> GetSessionAsync(
        Guid sessionId,
        CustomerSigningActor actor,
        CancellationToken cancellationToken)
    {
        var session = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();

        var (handler, document) = await LoadDocumentAsync(session, cancellationToken);
        var rounds = ReadRounds(session);
        EnsureCanViewSession(document, rounds, actor);

        var latestResend = await LoadLatestResendRequestAsync(session.Id, cancellationToken);
        var (hasSignedOther, isSuperseded) = await CheckDocumentSigningStateAsync(session, cancellationToken);

        return BuildDetailDto(session, document, handler, rounds, actor, latestResend, hasSignedOther, isSuperseded);
    }

    public async Task<SigningPdfFileResult> OpenPdfAsync(
        Guid sessionId,
        CustomerSigningActor actor,
        CancellationToken cancellationToken)
    {
        var session = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();

        var (_, document) = await LoadDocumentAsync(session, cancellationToken);
        var rounds = ReadRounds(session);
        EnsureCanViewSession(document, rounds, actor);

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

    public async Task<RequestCustomerOtpResponse> RequestOtpAsync(
        Guid sessionId,
        CustomerSigningActor actor,
        CancellationToken cancellationToken)
    {
        var session = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();

        var (_, document) = await LoadDocumentAsync(session, cancellationToken);
        var rounds = ReadRounds(session);
        EnsureCanViewSession(document, rounds, actor);

        var activeRound = EnsureCanOperateActiveCustomerRound(session, document, rounds, actor, "esign.otp");

        // Không ghi mã OTP vào SystemAuditLog (ADR 0015).
        var issued = otpStore.IssueOtp(session.Id, activeRound.Order, activeRound.SignerEmail);

        return new RequestCustomerOtpResponse(
            Sent: true,
            ExpiresInSeconds: issued.ExpiresInSeconds,
            CooldownSeconds: issued.CooldownSeconds,
            MaskedRecipient: MaskEmail(activeRound.SignerEmail),
            DevOtpCode: environment.IsDevelopment() ? issued.Code : null);
    }

    public async Task<SubmitCustomerSignResponse> SubmitSignAsync(
        Guid sessionId,
        CustomerSigningActor actor,
        SubmitCustomerSignRequest request,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var normalizedKey = NormalizeOptionalIdempotencyKey(idempotencyKey);

        var snapshot = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();

        var (_, document) = await LoadDocumentAsync(snapshot, cancellationToken);
        var snapshotRounds = ReadRounds(snapshot);
        EnsureCanViewSession(document, snapshotRounds, actor);

        // Chống gửi trùng (double submit) khi Khách hàng gửi lại cùng Idempotency-Key sau khi lượt ký đã được ghi nhận.
        if (normalizedKey is not null)
        {
            var customerRound = snapshotRounds.FirstOrDefault(r => IsDesignatedCustomerRound(r, actor));
            var alreadySignedByCustomer = snapshot.Status == EsignSessionStatuses.Signed
                || customerRound?.Status == EsignSignRoundStatuses.Signed;

            if (alreadySignedByCustomer)
            {
                var expectedEventId = customerRound is not null
                    ? BuildCustomerOtpEventId(snapshot.Id, customerRound.Order, normalizedKey)
                    : null;
                var matchedByCallback = expectedEventId is not null
                    && string.Equals(customerRound?.CallbackEventId, expectedEventId, StringComparison.Ordinal);

                if (matchedByCallback || await HasMatchingCustomerAuditKeyAsync(
                    snapshot.Id,
                    "CustomerConfirmElectronicSigning",
                    normalizedKey,
                    cancellationToken))
                {
                    return new SubmitCustomerSignResponse(
                        SessionId: snapshot.Id,
                        RoundOrder: customerRound?.Order ?? 2,
                        ExternalTransactionId: snapshot.ExternalTransactionId ?? string.Empty,
                        Status: snapshot.Status,
                        AwaitingCallback: false,
                        SigningUrl: null,
                        SignedAtUtc: customerRound?.SignedAt);
                }
            }
        }

        var activeRound = EnsureCanOperateActiveCustomerRound(snapshot, document, snapshotRounds, actor, "esign.sign");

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

        // Kiểm chứng toàn vẹn bản PDF trên đĩa khớp mã băm đã lưu và mã băm Khách hàng vừa xem (UC-60 bước 2-4).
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

        // Xác thực OTP 6 chữ số (UC-60 bước 6). Sai OTP trả 400 và giữ nguyên trạng thái phiên ký để thử lại.
        otpStore.VerifyAndConsume(snapshot.Id, activeRound.Order, activeRound.SignerEmail, request.OtpCode);

        var now = clock.GetUtcNow();
        var eventId = normalizedKey is not null
            ? BuildCustomerOtpEventId(snapshot.Id, activeRound.Order, normalizedKey)
            : $"customer-otp-evt-{Guid.NewGuid():N}";

        // Chuyển kết quả xác thực ký về EsignService qua cơ chế callback chuẩn trước khi ghi nhật ký xác nhận,
        // đảm bảo nếu callback lỗi sẽ không để lại audit log mồ côi làm sai lệch Idempotency-Key khi thử lại.
        var callback = new EsignCallback(
            EventId: eventId,
            ExternalTransactionId: snapshot.ExternalTransactionId,
            SessionId: snapshot.Id,
            PdfHash: snapshot.PdfHash,
            RoundOrder: activeRound.Order,
            SignerEmail: activeRound.SignerEmail,
            Outcome: EsignSignRoundStatuses.Signed,
            FailureReason: null,
            OccurredAtUtc: now);

        var callbackResult = await esignService.ApplyCallbackAsync(callback, cancellationToken);

        // Ghi nhận nhật ký xác nhận ký sau khi callback đã commit thành công (không lưu OTP hay token theo ADR 0015).
        db.Set<SystemAuditLog>().Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            CustomerAccountId = actor.CustomerAccountId,
            Action = "CustomerConfirmElectronicSigning",
            EntityType = nameof(EsignSession),
            EntityId = snapshot.Id,
            EntityCode = document.Code,
            StatusBefore = snapshot.Status,
            StatusAfter = callbackResult.Status,
            Note = normalizedKey,
            ChangesJson = JsonSerializer.Serialize(new
            {
                roundOrder = activeRound.Order,
                signatureMethod,
                authChannel = actor.IsLinkToken ? "SigningLinkToken" : "CustomerPortalAccount",
                pdfHash = snapshot.PdfHash,
            }, JsonOptions),
            CreatedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);

        return new SubmitCustomerSignResponse(
            SessionId: snapshot.Id,
            RoundOrder: activeRound.Order,
            ExternalTransactionId: snapshot.ExternalTransactionId,
            Status: callbackResult.Status,
            AwaitingCallback: false,
            SigningUrl: null,
            SignedAtUtc: now);
    }

    public async Task<CustomerSigningSessionDetailDto> DeclineAsync(
        Guid sessionId,
        CustomerSigningActor actor,
        DeclineCustomerSignRequest request,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var trimmedReason = ValidateRequiredReason(request?.Reason, "esign.customer.decline");
        var normalizedKey = NormalizeOptionalIdempotencyKey(idempotencyKey);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var session = await LoadForUpdateAsync(sessionId, cancellationToken);
        var (handler, document) = await LoadDocumentAsync(session, cancellationToken);
        var rounds = ReadRounds(session);
        EnsureCanViewSession(document, rounds, actor);

        // Chống gửi trùng khi Khách hàng bấm xác nhận từ chối nhiều lần với cùng Idempotency-Key.
        if (session.Status == EsignSessionStatuses.Cancelled && normalizedKey is not null)
        {
            var replayed = await HasMatchingCustomerAuditKeyAsync(
                session.Id,
                "CustomerDeclineElectronicSigning",
                normalizedKey,
                cancellationToken);
            if (replayed)
            {
                await transaction.CommitAsync(cancellationToken);
                return await GetSessionAsync(sessionId, actor, cancellationToken);
            }
        }

        var activeRound = EnsureCanOperateActiveCustomerRound(session, document, rounds, actor, "esign.customer.decline");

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

        // UC-61, PB-62, PAY-07, ADR 0015:
        // Chuyển Phiên ký sang Hủy ký; Hợp đồng và Phụ lục giữ kết quả duyệt, Bảng thanh toán về Yêu cầu sửa.
        await handler.OnSigningStoppedAsync(session.DocumentId, null, trimmedReason, now, cancellationToken);
        session.Status = EsignSessionStatuses.Cancelled;
        session.FailureReason = trimmedReason;
        session.SignRounds = JsonSerializer.Serialize(rounds, JsonOptions);
        session.UpdatedAt = now;

        db.Set<SystemAuditLog>().Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            CustomerAccountId = actor.CustomerAccountId,
            Action = "CustomerDeclineElectronicSigning",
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
                authChannel = actor.IsLinkToken ? "SigningLinkToken" : "CustomerPortalAccount",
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
                    idempotencyKey = $"customer-decline-cancel-{session.Id:N}",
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
                purpose = "CustomerSigningDeclined",
                roundOrder = activeRound.Order,
                reason = trimmedReason,
                recipientUserId = document.OwnerId,
                session.Status,
            }, JsonOptions),
            CreatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetSessionAsync(sessionId, actor, cancellationToken);
    }

    public async Task<RequestCustomerResendResponse> RequestResendAsync(
        Guid sessionId,
        CustomerSigningActor actor,
        RequestCustomerResendRequest request,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var trimmedReason = ValidateRequiredReason(request?.Reason, "esign.customer.resend_request");
        var normalizedKey = NormalizeOptionalIdempotencyKey(idempotencyKey);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var session = await LoadForUpdateAsync(sessionId, cancellationToken);
        var (handler, document) = await LoadDocumentAsync(session, cancellationToken);
        var rounds = ReadRounds(session);
        EnsureCanViewSession(document, rounds, actor);

        // Chống gửi trùng khi Khách hàng gửi lại cùng Idempotency-Key.
        if (normalizedKey is not null)
        {
            var existingRequest = await FindExistingResendByAuditKeyAsync(session.Id, normalizedKey, cancellationToken);
            if (existingRequest is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                return new RequestCustomerResendResponse(
                    RequestId: existingRequest.Id,
                    RequestCode: existingRequest.RequestCode,
                    SessionId: session.Id,
                    SessionStatus: session.Status,
                    Status: existingRequest.Status,
                    Reason: existingRequest.Reason ?? existingRequest.Content,
                    CreatedAtUtc: existingRequest.CreatedAt,
                    Duplicate: true);
            }
        }

        var (hasSignedOther, isSuperseded) = await CheckDocumentSigningStateAsync(session, cancellationToken);

        EnsureCanRequestResend(session, document, handler, rounds, actor, hasSignedOther, isSuperseded);

        var now = clock.GetUtcNow();

        // Dùng chung khóa advisory với SubmitServiceRegistration / SubmitFeedback để cấp mã YC-YYYY-NNNN duy nhất.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(6006051)", cancellationToken);
        var prefix = $"YC-{now.Year}-";
        var sequence = await db.Set<CustomerRequest>()
            .CountAsync(r => r.RequestCode.StartsWith(prefix), cancellationToken) + 1;
        var requestCode = $"{prefix}{sequence:D4}";

        var resendRequest = new CustomerRequest
        {
            Id = Guid.NewGuid(),
            RequestCode = requestCode,
            RequestType = SigningResendRequestType,
            CustomerAccountId = actor.CustomerAccountId,
            CustomerId = document.CustomerId,
            ContactName = actor.DisplayName,
            ContactEmail = actor.Email,
            RelatedEntityType = nameof(EsignSession),
            RelatedEntityId = session.Id,
            Reason = trimmedReason,
            Content = $"Đề nghị gửi lại phiên ký cho {document.DocumentTypeName} {document.Code}: {trimmedReason}",
            Status = SubmittedRequestStatus,
            AssignedTo = document.OwnerId,
            CreatedAt = now,
        };
        db.Add(resendRequest);

        // UC-61, ADR 0015: Lưu đề nghị gửi lại riêng, KHÔNG đổi trạng thái Phiên ký và KHÔNG đổi kết quả phê duyệt nội bộ.
        db.Set<SystemAuditLog>().Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            CustomerAccountId = actor.CustomerAccountId,
            Action = "RequestSigningResend",
            EntityType = nameof(EsignSession),
            EntityId = session.Id,
            EntityCode = document.Code,
            StatusBefore = session.Status,
            StatusAfter = session.Status,
            Note = trimmedReason,
            ChangesJson = JsonSerializer.Serialize(new
            {
                requestId = resendRequest.Id,
                requestCode,
                reason = trimmedReason,
                authChannel = actor.IsLinkToken ? "SigningLinkToken" : "CustomerPortalAccount",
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
                purpose = "SigningResendRequested",
                requestId = resendRequest.Id,
                requestCode,
                reason = trimmedReason,
                recipientUserId = document.OwnerId,
                session.Status,
            }, JsonOptions),
            CreatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new RequestCustomerResendResponse(
            RequestId: resendRequest.Id,
            RequestCode: requestCode,
            SessionId: session.Id,
            SessionStatus: session.Status,
            Status: resendRequest.Status,
            Reason: trimmedReason,
            CreatedAtUtc: now,
            Duplicate: false);
    }

    private CustomerSigningSessionDetailDto BuildDetailDto(
        EsignSession session,
        SigningDocumentInfo document,
        ISigningDocumentHandler handler,
        List<EsignSignRoundItem> rounds,
        CustomerSigningActor actor,
        CustomerRequest? latestResend,
        bool hasSignedOther,
        bool isSuperseded)
    {
        var activeRound = FindActiveRound(rounds);
        var isDesignatedActiveCustomer = session.Status == EsignSessionStatuses.Signing
            && activeRound is not null
            && IsDesignatedCustomerRound(activeRound, actor);

        var canSign = isDesignatedActiveCustomer
            && document.IsApprovedForSigning
            && !document.IsRevoked
            && !string.IsNullOrWhiteSpace(session.ExternalTransactionId);

        var canDecline = isDesignatedActiveCustomer && !document.IsRevoked;
        var canRequestResend = CanRequestResend(session, document, handler, rounds, actor, hasSignedOther, isSuperseded);

        var completedAt = session.Status == EsignSessionStatuses.Signed
            ? rounds.Where(r => r.SignedAt.HasValue).Select(r => r.SignedAt!.Value).DefaultIfEmpty().Max()
            : (DateTimeOffset?)null;
        if (completedAt == default(DateTimeOffset))
        {
            completedAt = session.UpdatedAt;
        }

        string? resendStatus = latestResend is null
            ? null
            : $"Đã tiếp nhận đề nghị gửi lại ({latestResend.RequestCode}) với lý do: \"{latestResend.Reason ?? latestResend.Content}\". Bộ phận phụ trách sẽ xem xét xử lý.";

        return new CustomerSigningSessionDetailDto(
            Id: session.Id,
            Code: BuildSessionCode(session),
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
            CompletedAtUtc: completedAt,
            FailureReason: session.FailureReason,
            PreviousSessionId: session.PreviousSessionId,
            IsVersionStale: false,
            IsDocumentRevoked: document.IsRevoked,
            CanSign: canSign,
            CanDecline: canDecline,
            CanRequestResend: canRequestResend,
            ResendRequestStatus: resendStatus,
            SignRounds: rounds.OrderBy(r => r.Order).Select(MapRound).ToList());
    }

    private static void EnsureCanViewSession(
        SigningDocumentInfo document,
        List<EsignSignRoundItem> rounds,
        CustomerSigningActor actor)
    {
        if (actor.IsLinkToken)
        {
            var matchedRound = rounds.FirstOrDefault(r =>
                string.Equals(r.Party, EsignSignerParties.Customer, StringComparison.OrdinalIgnoreCase) &&
                (!actor.TokenRoundOrder.HasValue || r.Order == actor.TokenRoundOrder.Value) &&
                string.Equals(r.SignerEmail, actor.Email, StringComparison.OrdinalIgnoreCase));

            if (matchedRound is null)
            {
                throw new EsignException(EsignError.Forbidden, "esign.customer.forbidden_link_scope",
                    "Liên kết ký không khớp với người ký được chỉ định của Phiên ký này.");
            }

            return;
        }

        if (!actor.CustomerId.HasValue || actor.CustomerId.Value != document.CustomerId)
        {
            throw new EsignException(EsignError.Forbidden, "esign.customer.forbidden_customer_scope",
                "Tài khoản của quý khách không thuộc phạm vi Khách hàng của Phiên ký này.");
        }
    }

    private static EsignSignRoundItem EnsureCanOperateActiveCustomerRound(
        EsignSession session,
        SigningDocumentInfo document,
        List<EsignSignRoundItem> rounds,
        CustomerSigningActor actor,
        string errorPrefix)
    {
        if (document.IsRevoked)
        {
            throw new EsignException(EsignError.Conflict, $"{errorPrefix}.document_revoked",
                "Hồ sơ đã bị thu hồi hoặc hủy nên không thể thao tác trên Phiên ký này.");
        }

        if (session.Status == EsignSessionStatuses.Signed)
        {
            throw new EsignException(EsignError.Conflict, $"{errorPrefix}.already_signed",
                "Phiên ký đã hoàn tất đầy đủ các lượt ký.");
        }

        if (session.Status != EsignSessionStatuses.Signing)
        {
            throw new EsignException(EsignError.Conflict, $"{errorPrefix}.session_not_signing",
                "Chỉ có thể thao tác khi Phiên ký đang ở trạng thái Đang ký.");
        }

        var activeRound = FindActiveRound(rounds)
            ?? throw new EsignException(EsignError.Conflict, $"{errorPrefix}.no_active_round",
                "Phiên ký hiện không có Lượt ký nào đang mở.");

        if (!string.Equals(activeRound.Party, EsignSignerParties.Customer, StringComparison.OrdinalIgnoreCase))
        {
            throw new EsignException(EsignError.Conflict, $"{errorPrefix}.waiting_previous_round",
                "Phiên ký hiện đang chờ Lượt ký nội bộ hoàn tất trước khi mở lượt của Khách hàng.");
        }

        if (!IsDesignatedCustomerRound(activeRound, actor))
        {
            throw new EsignException(EsignError.Forbidden, $"{errorPrefix}.forbidden_not_designated_signer",
                "Chỉ người ký phía Khách hàng được chỉ định ở Lượt ký hiện tại mới được phép thực hiện thao tác này.");
        }

        if (!document.IsApprovedForSigning)
        {
            throw new EsignException(EsignError.Conflict, $"{errorPrefix}.document_not_signable",
                "Hồ sơ không còn ở trạng thái hợp lệ để thực hiện ký điện tử.");
        }

        return activeRound;
    }

    private static bool CanRequestResend(
        EsignSession session,
        SigningDocumentInfo document,
        ISigningDocumentHandler handler,
        List<EsignSignRoundItem> rounds,
        CustomerSigningActor actor,
        bool hasSignedOther,
        bool isSuperseded)
    {
        if (document.IsRevoked || hasSignedOther || isSuperseded)
        {
            return false;
        }

        if (session.Status is EsignSessionStatuses.PendingSend or EsignSessionStatuses.Signed)
        {
            return false;
        }

        if (handler.GetResendBlockReason(document) is not null)
        {
            return false;
        }

        if (session.Status == EsignSessionStatuses.Signing)
        {
            var activeRound = FindActiveRound(rounds);
            return activeRound is not null && IsDesignatedCustomerRound(activeRound, actor);
        }

        // Phiên ký Failed hoặc Cancelled chưa bị thay thế: cho phép người ký phía Khách hàng đề nghị gửi lại.
        return rounds.Any(r => IsDesignatedCustomerRound(r, actor));
    }

    private static void EnsureCanRequestResend(
        EsignSession session,
        SigningDocumentInfo document,
        ISigningDocumentHandler handler,
        List<EsignSignRoundItem> rounds,
        CustomerSigningActor actor,
        bool hasSignedOther,
        bool isSuperseded)
    {
        if (document.IsRevoked)
        {
            throw new EsignException(EsignError.Conflict, "esign.customer.resend_request.document_revoked",
                "Hồ sơ đã bị thu hồi hoặc hủy nên không thể đề nghị gửi lại phiên ký.");
        }

        if (session.Status == EsignSessionStatuses.Signed || hasSignedOther)
        {
            throw new EsignException(EsignError.Conflict, "esign.customer.resend_request.already_signed",
                "Hồ sơ đã hoàn tất ký điện tử nên không thể đề nghị gửi lại phiên ký.");
        }

        if (isSuperseded)
        {
            throw new EsignException(EsignError.Conflict, "esign.customer.resend_request.session_superseded",
                "Phiên ký này đã được thay thế bởi một Phiên ký mới hơn. Vui lòng kiểm tra Phiên ký mới nhất.");
        }

        if (session.Status == EsignSessionStatuses.PendingSend)
        {
            throw new EsignException(EsignError.Conflict, "esign.customer.resend_request.pending_send",
                "Phiên ký đang chờ khởi tạo giao dịch, chưa thể đề nghị gửi lại.");
        }

        if (handler.GetResendBlockReason(document) is { } blockReason)
        {
            throw new EsignException(EsignError.Conflict, blockReason.Code, blockReason.Message);
        }

        if (session.Status == EsignSessionStatuses.Signing)
        {
            var activeRound = FindActiveRound(rounds);
            if (activeRound is null || !string.Equals(activeRound.Party, EsignSignerParties.Customer, StringComparison.OrdinalIgnoreCase))
            {
                throw new EsignException(EsignError.Conflict, "esign.customer.resend_request.not_customer_turn",
                    "Chỉ có thể đề nghị gửi lại khi phiên ký đang ở lượt Khách hàng hoặc ở trạng thái Ký thất bại / Hủy ký.");
            }

            if (!IsDesignatedCustomerRound(activeRound, actor))
            {
                throw new EsignException(EsignError.Forbidden, "esign.customer.resend_request.forbidden_not_designated_signer",
                    "Chỉ người ký phía Khách hàng được chỉ định mới có thể đề nghị gửi lại phiên ký.");
            }

            return;
        }

        if (!rounds.Any(r => IsDesignatedCustomerRound(r, actor)))
        {
            throw new EsignException(EsignError.Forbidden, "esign.customer.resend_request.forbidden_not_designated_signer",
                "Chỉ người ký phía Khách hàng được chỉ định mới có thể đề nghị gửi lại phiên ký.");
        }
    }

    private static bool IsDesignatedCustomerRound(EsignSignRoundItem round, CustomerSigningActor actor)
    {
        if (!string.Equals(round.Party, EsignSignerParties.Customer, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (actor.IsLinkToken && actor.TokenRoundOrder.HasValue && round.Order != actor.TokenRoundOrder.Value)
        {
            return false;
        }

        if (!actor.IsLinkToken
            && actor.CustomerAccountId.HasValue
            && round.SignerUserId.HasValue
            && round.SignerUserId.Value == actor.CustomerAccountId.Value)
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(round.SignerEmail)
            && !string.IsNullOrWhiteSpace(actor.Email)
            && string.Equals(round.SignerEmail.Trim(), actor.Email.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private async Task<(ISigningDocumentHandler Handler, SigningDocumentInfo Document)> LoadDocumentAsync(
        EsignSession session,
        CancellationToken cancellationToken)
    {
        var handler = documentHandlers.FirstOrDefault(item =>
                string.Equals(item.DocumentType, session.DocumentType, StringComparison.OrdinalIgnoreCase))
            ?? throw new EsignException(EsignError.Conflict, "esign.document.unsupported_type",
                "Loại hồ sơ của Phiên ký chưa được hỗ trợ.");

        var document = await handler.GetDocumentAsync(session.DocumentId, cancellationToken)
            ?? throw new EsignException(EsignError.NotFound, "esign.document.not_found",
                "Không tìm thấy Hồ sơ tương ứng với Phiên ký.");

        return (handler, document);
    }

    private async Task<EsignSession> LoadForUpdateAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM esign_sessions WHERE id = {sessionId} FOR UPDATE", cancellationToken);
        return await db.Set<EsignSession>().SingleOrDefaultAsync(session => session.Id == sessionId, cancellationToken)
            ?? throw SessionNotFound();
    }

    private async Task<(bool HasSignedOther, bool IsSuperseded)> CheckDocumentSigningStateAsync(
        EsignSession session,
        CancellationToken cancellationToken)
    {
        var otherSessions = await db.Set<EsignSession>().AsNoTracking()
            .Where(item => item.DocumentType == session.DocumentType
                && item.DocumentId == session.DocumentId
                && item.Id != session.Id)
            .Select(item => new { item.Status, item.PreviousSessionId })
            .ToListAsync(cancellationToken);

        var hasSignedOther = otherSessions.Any(item => item.Status == EsignSessionStatuses.Signed);
        var isSuperseded = otherSessions.Any(item =>
            item.PreviousSessionId == session.Id
            || EsignSessionStatuses.ActiveStatuses.Contains(item.Status));

        return (hasSignedOther, isSuperseded);
    }

    private async Task<CustomerRequest?> LoadLatestResendRequestAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await db.Set<CustomerRequest>().AsNoTracking()
            .Where(r => r.RequestType == SigningResendRequestType
                && r.RelatedEntityType == nameof(EsignSession)
                && r.RelatedEntityId == sessionId)
            .OrderByDescending(r => r.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<bool> HasMatchingCustomerAuditKeyAsync(
        Guid sessionId,
        string action,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var logs = await db.Set<SystemAuditLog>().AsNoTracking()
            .Where(log => log.EntityType == nameof(EsignSession)
                && log.EntityId == sessionId
                && log.Action == action)
            .OrderByDescending(log => log.CreatedAt)
            .Take(20)
            .Select(log => new { log.Note, log.ChangesJson })
            .ToListAsync(cancellationToken);

        foreach (var log in logs)
        {
            if (string.Equals(log.Note, idempotencyKey, StringComparison.Ordinal))
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(log.ChangesJson))
            {
                continue;
            }

            try
            {
                using var doc = JsonDocument.Parse(log.ChangesJson);
                if (doc.RootElement.TryGetProperty("idempotencyKey", out var prop)
                    && prop.ValueKind == JsonValueKind.String
                    && string.Equals(prop.GetString(), idempotencyKey, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            catch (JsonException)
            {
                // Bỏ qua bản ghi JSON không chuẩn
            }
        }

        return false;
    }

    private async Task<CustomerRequest?> FindExistingResendByAuditKeyAsync(
        Guid sessionId,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var logs = await db.Set<SystemAuditLog>().AsNoTracking()
            .Where(log => log.EntityType == nameof(EsignSession)
                && log.EntityId == sessionId
                && log.Action == "RequestSigningResend"
                && log.ChangesJson != null)
            .OrderByDescending(log => log.CreatedAt)
            .Take(20)
            .Select(log => log.ChangesJson!)
            .ToListAsync(cancellationToken);

        foreach (var json in logs)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("idempotencyKey", out var keyProp)
                    && keyProp.ValueKind == JsonValueKind.String
                    && string.Equals(keyProp.GetString(), idempotencyKey, StringComparison.Ordinal)
                    && doc.RootElement.TryGetProperty("requestId", out var idProp)
                    && idProp.TryGetGuid(out var requestId))
                {
                    return await db.Set<CustomerRequest>().AsNoTracking()
                        .SingleOrDefaultAsync(r => r.Id == requestId, cancellationToken);
                }
            }
            catch (JsonException)
            {
                // Bỏ qua
            }
        }

        return null;
    }

    private async Task<(Stream Stream, string VerifiedHash)> OpenAndVerifyPdfStreamAsync(
        string storagePath,
        string expectedHash,
        CancellationToken cancellationToken)
    {
        var stream = storage.OpenRead(storagePath)
            ?? throw new EsignException(EsignError.NotFound, "esign.pdf.not_found",
                "Không tìm thấy tệp PDF cố định của Phiên ký.");

        try
        {
            await EnsureValidPdfHeaderAsync(stream, "esign.pdf.invalid", cancellationToken);
            stream.Position = 0;
            var actualHash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
            if (!string.IsNullOrWhiteSpace(expectedHash) && !HashMatches(expectedHash, actualHash))
            {
                await stream.DisposeAsync();
                throw new EsignException(EsignError.Conflict, "esign.pdf.hash_mismatch",
                    "Tệp PDF trên hệ thống không khớp với mã băm đã khóa khi gửi ký.");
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
        if (await stream.ReadAtLeastAsync(header, header.Length, false, cancellationToken) != header.Length ||
            !header.AsSpan().SequenceEqual("%PDF-"u8))
        {
            throw new EsignException(EsignError.Conflict, errorCode, "Tệp của Phiên ký không phải định dạng PDF hợp lệ.");
        }
    }

    private static string ValidateRequiredReason(string? reason, string errorPrefix)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new EsignException(EsignError.Invalid, $"{errorPrefix}.reason_required",
                "Vui lòng nhập lý do cụ thể trước khi xác nhận.");
        }

        if (trimmed.Length > MaxReasonLength)
        {
            throw new EsignException(EsignError.Invalid, $"{errorPrefix}.reason_too_long",
                $"Lý do không được vượt quá {MaxReasonLength} ký tự.");
        }

        return trimmed;
    }

    private static string? NormalizeOptionalIdempotencyKey(string? rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            return null;
        }

        var trimmed = rawKey.Trim();
        if (trimmed.Length > MaxIdempotencyKeyLength)
        {
            throw new EsignException(EsignError.Invalid, "esign.idempotency_key.too_long",
                $"Idempotency-Key không được vượt quá {MaxIdempotencyKeyLength} ký tự.");
        }

        return trimmed;
    }

    private static string ValidateSignatureInput(string? rawMethod, string? imageDataUrl)
    {
        var method = string.IsNullOrWhiteSpace(rawMethod) ? "stamp" : rawMethod.Trim().ToLowerInvariant();
        if (method is not ("stamp" or "drawn"))
        {
            throw new EsignException(EsignError.Invalid, "esign.sign.invalid_signature_method",
                "Hình thức chữ ký không hợp lệ. Chỉ chấp nhận 'stamp' hoặc 'drawn'.");
        }

        if (method == "drawn")
        {
            var data = imageDataUrl?.Trim() ?? string.Empty;
            if (!data.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) || data.Length > MaxDrawnSignatureLength)
            {
                throw new EsignException(EsignError.Invalid, "esign.sign.invalid_drawn_signature",
                    "Dữ liệu chữ ký tay không hợp lệ hoặc vượt quá kích thước cho phép.");
            }
        }

        return method;
    }

    private static SigningRoundDto MapRound(EsignSignRoundItem round)
    {
        var partyLabel = string.Equals(round.Party, EsignSignerParties.Director, StringComparison.OrdinalIgnoreCase)
            ? "Ban Giám đốc"
            : string.Equals(round.Party, EsignSignerParties.Customer, StringComparison.OrdinalIgnoreCase)
                ? "Đại diện Khách hàng"
                : round.Party;

        return new SigningRoundDto(
            Id: $"round-{round.Order}",
            OrderNo: round.Order,
            Order: round.Order,
            Party: round.Party,
            PartyLabel: partyLabel,
            SignerUserId: string.Equals(round.Party, EsignSignerParties.Customer, StringComparison.OrdinalIgnoreCase)
                ? round.SignerUserId
                : null,
            SignerName: round.SignerName,
            SignerEmail: round.SignerEmail,
            SignerTitle: null,
            Status: round.Status,
            SignedAtUtc: round.SignedAt,
            Reason: round.Note,
            SignatureProviderRef: round.CallbackEventId);
    }

    private static string BuildCustomerOtpEventId(Guid sessionId, int roundOrder, string idempotencyKey) =>
        $"customer-otp-evt-{sessionId:N}-{roundOrder}-{idempotencyKey}";

    private static string BuildSessionCode(EsignSession session) =>
        $"KS-{session.CreatedAt.UtcDateTime.Year}-{session.Id.ToString("N")[..8].ToUpperInvariant()}";

    private static string ExtractPdfFileName(string storagePath, string documentCode)
    {
        var rawName = Path.GetFileName(storagePath);
        if (!string.IsNullOrWhiteSpace(rawName) && rawName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return rawName;
        }

        var safeCode = string.IsNullOrWhiteSpace(documentCode) ? "ho-so-ky-dien-tu" : documentCode.Trim();
        return $"{safeCode}.pdf";
    }

    private static string MaskEmail(string email)
    {
        var trimmed = email.Trim();
        var at = trimmed.IndexOf('@');
        if (at <= 1)
        {
            return "***";
        }

        var local = trimmed[..at];
        var domain = trimmed[at..];
        var visible = Math.Min(2, local.Length);
        return $"{local[..visible]}***{domain}";
    }

    private static List<EsignSignRoundItem> ReadRounds(EsignSession session) =>
        JsonSerializer.Deserialize<List<EsignSignRoundItem>>(session.SignRounds, JsonOptions) ?? [];

    private static EsignSignRoundItem? FindActiveRound(List<EsignSignRoundItem> rounds)
    {
        var ordered = rounds.OrderBy(item => item.Order).ToList();
        var active = ordered.FirstOrDefault(item => item.Status == EsignSignRoundStatuses.InProgress);
        if (active is null)
        {
            return null;
        }

        return ordered.Where(item => item.Order < active.Order)
            .All(item => item.Status == EsignSignRoundStatuses.Signed)
            ? active
            : null;
    }

    private static bool HashMatches(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static EsignException SessionNotFound() =>
        new(EsignError.NotFound, "esign.session.not_found", "Không tìm thấy Phiên ký điện tử.");
}
