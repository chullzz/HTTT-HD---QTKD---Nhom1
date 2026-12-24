using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Signing;

public sealed record SigningDirectorCandidateDto(
    Guid UserId,
    string FullName,
    string Email,
    string RoleCode,
    string RoleName);

public sealed record SigningCustomerCandidateDto(
    Guid? CustomerAccountId,
    string FullName,
    string Email,
    string Source);

public sealed record SigningPdfInfoDto(
    string FileName,
    long SizeBytes,
    bool FromAttachment);

public sealed record ContractSigningRoundDto(
    int Order,
    string Party,
    string SignerName,
    string SignerEmail,
    Guid? SignerUserId,
    string Status,
    DateTimeOffset? SignedAt,
    string? Note);

public sealed record EsignSessionSummaryDto(
    Guid Id,
    string DocumentType,
    Guid DocumentId,
    string PdfFilePath,
    string PdfHash,
    string? ExternalTransactionId,
    string Status,
    string? FailureReason,
    int RetryCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<ContractSigningRoundDto> Rounds);

public sealed record ContractSigningPreviewDto(
    Guid ContractId,
    string Code,
    string Name,
    bool IsAddendum,
    string Status,
    int Version,
    bool CanSend,
    string? CannotSendReason,
    SigningPdfInfoDto? Pdf,
    IReadOnlyList<SigningDirectorCandidateDto> DirectorCandidates,
    IReadOnlyList<SigningCustomerCandidateDto> CustomerCandidates,
    EsignSessionSummaryDto? ActiveSession,
    EsignSessionSummaryDto? LatestSession);

public sealed record SendContractForSigningInput(
    int ExpectedVersion,
    Guid DirectorUserId,
    string? CustomerSignerName,
    string? CustomerSignerEmail,
    Guid? CustomerAccountId = null);

public sealed record SendContractForSigningResultDto(
    EsignSessionSummaryDto Session,
    bool DispatchPending,
    string Message);

public sealed record SigningOperationResult<T>(
    int StatusCode,
    T? Data = default,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    IReadOnlyDictionary<string, string[]>? Errors = null);

/// <summary>
/// Hồ sơ cần gửi ký. <c>OnCreating</c> chạy trong transaction sau khi khóa Hồ sơ và loại trừ gửi trùng:
/// trả lỗi để dừng, hoặc đổi trạng thái Hồ sơ để commit cùng Phiên ký.
/// </summary>
internal sealed record SigningTarget(
    string DocumentType,
    Guid DocumentId,
    string Code,
    Guid CustomerId,
    Func<CancellationToken, Task<(string PdfFilePath, string PdfHash)>> PreparePdf,
    Func<CancellationToken, Task> Lock,
    string DispatchPendingMessage,
    Func<DateTimeOffset, CancellationToken, Task<SigningOperationResult<SendContractForSigningResultDto>?>>? OnCreating = null);

/// <summary>
/// UC-16, PB-18, TASK-66: Xem trước cấu hình người ký theo vai trò và gửi Hợp đồng / Phụ lục Đã duyệt đi ký điện tử.
/// Tuân thủ ADR 0015 (phiên ký dùng chung, 2 lượt Ban Giám đốc -> Khách hàng) và ADR 0003 (không đổi trạng thái Hợp đồng).
/// </summary>
public sealed class ContractSigningService(
    AppDbContext db,
    IAttachmentStorage storage,
    EsignService esignService,
    TimeProvider clock)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<SigningOperationResult<ContractSigningPreviewDto>> GetPreviewAsync(
        Guid contractId,
        Guid currentUserId,
        bool canSubmitContract,
        bool canSubmitAmendment,
        CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>()
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == contractId, cancellationToken);

        if (contract is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "signing.contract_not_found",
                ErrorMessage: "Không tìm thấy hồ sơ hợp đồng hoặc phụ lục.");
        }

        var docType = ResolveDocumentType(contract);
        var sessions = await db.Set<EsignSession>()
            .AsNoTracking()
            .Where(s => s.DocumentType == docType && s.DocumentId == contract.Id)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(cancellationToken);

        var activeSession = sessions.FirstOrDefault(IsActiveSession);
        var latestSession = sessions.FirstOrDefault();

        var directorCandidates = await LoadDirectorCandidatesAsync(cancellationToken);
        var customerCandidates = await LoadCustomerCandidatesAsync(contract.CustomerId, cancellationToken);

        var pdfAttachment = ResolvePdfAttachment(contract);
        var pdfInfo = pdfAttachment is not null
            ? new SigningPdfInfoDto(pdfAttachment.FileName, pdfAttachment.SizeBytes, FromAttachment: true)
            : new SigningPdfInfoDto($"{contract.Code}.pdf", 0, FromAttachment: false);

        var hasPermission = contract.IsAddendum ? canSubmitAmendment : canSubmitContract;
        string? cannotSendReason = null;
        if (contract.Status != ContractStatus.Approved)
        {
            cannotSendReason = "Chỉ gửi ký điện tử được hồ sơ đang ở trạng thái Đã duyệt.";
        }
        else if (!hasPermission || contract.CreatedBy != currentUserId)
        {
            cannotSendReason = "Chỉ Người phụ trách có quyền gửi duyệt mới được gửi ký điện tử hồ sơ này.";
        }
        else if (activeSession is not null)
        {
            cannotSendReason = "Hồ sơ đang có phiên ký điện tử hoạt động.";
        }

        return new(StatusCodes.Status200OK, Data: new ContractSigningPreviewDto(
            ContractId: contract.Id,
            Code: contract.Code,
            Name: contract.Name,
            IsAddendum: contract.IsAddendum,
            Status: contract.Status.ToString(),
            Version: contract.Version,
            CanSend: cannotSendReason is null,
            CannotSendReason: cannotSendReason,
            Pdf: pdfInfo,
            DirectorCandidates: directorCandidates,
            CustomerCandidates: customerCandidates,
            ActiveSession: activeSession is null ? null : ToSummary(activeSession),
            LatestSession: latestSession is null ? null : ToSummary(latestSession)));
    }

    public async Task<SigningOperationResult<SendContractForSigningResultDto>> SendAsync(
        Guid contractId,
        Guid currentUserId,
        bool canSubmitContract,
        bool canSubmitAmendment,
        string? ipAddress,
        string? idempotencyKeyRaw,
        SendContractForSigningInput input,
        CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>()
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == contractId, cancellationToken);

        if (contract is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "signing.contract_not_found",
                ErrorMessage: "Không tìm thấy hồ sơ hợp đồng hoặc phụ lục.");
        }

        var hasPermission = contract.IsAddendum ? canSubmitAmendment : canSubmitContract;
        if (!hasPermission || contract.CreatedBy != currentUserId)
        {
            return new(StatusCodes.Status403Forbidden,
                ErrorCode: "signing.forbidden",
                ErrorMessage: "Chỉ Người phụ trách có quyền gửi duyệt mới được gửi ký điện tử hồ sơ này.");
        }

        if (contract.Status != ContractStatus.Approved)
        {
            return new(StatusCodes.Status409Conflict,
                ErrorCode: "signing.contract_not_approved",
                ErrorMessage: $"Chỉ gửi ký điện tử được hồ sơ ở trạng thái Đã duyệt (hiện tại: {contract.Status}).");
        }

        if (contract.Version != input.ExpectedVersion)
        {
            return new(StatusCodes.Status409Conflict,
                ErrorCode: "signing.version_mismatch",
                ErrorMessage: "Hồ sơ vừa được cập nhật. Vui lòng tải lại trước khi gửi ký.");
        }

        return await SendDocumentAsync(
            new SigningTarget(
                DocumentType: ResolveDocumentType(contract),
                DocumentId: contract.Id,
                Code: contract.Code,
                CustomerId: contract.CustomerId,
                PreparePdf: ct => PreparePdfAsync(contract, ct),
                Lock: ct => db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM contracts WHERE id = {contract.Id} FOR UPDATE", ct),
                DispatchPendingMessage: "Đã lưu phiên ký và đưa vào hàng đợi gửi lại tự động; hồ sơ vẫn giữ trạng thái Đã duyệt."),
            currentUserId,
            ipAddress,
            idempotencyKeyRaw,
            input,
            cancellationToken);
    }

    /// <summary>
    /// Phần gửi ký dùng chung cho mọi Loại hồ sơ: kiểm tra người ký, tạo Phiên ký + OutboxEvent + nhật ký trong một transaction
    /// rồi gửi sang dịch vụ ký. Nơi gọi tự kiểm tra quyền và trạng thái Hồ sơ trước.
    /// </summary>
    internal async Task<SigningOperationResult<SendContractForSigningResultDto>> SendDocumentAsync(
        SigningTarget target,
        Guid currentUserId,
        string? ipAddress,
        string? idempotencyKeyRaw,
        SendContractForSigningInput input,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var directors = await LoadDirectorCandidatesAsync(cancellationToken);
        var director = directors.SingleOrDefault(d => d.UserId == input.DirectorUserId);
        if (director is null)
        {
            errors["directorUserId"] = ["Vui lòng chọn người ký thuộc vai trò Ban Giám đốc đang hoạt động."];
        }

        var customerName = string.IsNullOrWhiteSpace(input.CustomerSignerName) ? null : input.CustomerSignerName.Trim();
        var customerEmail = string.IsNullOrWhiteSpace(input.CustomerSignerEmail) ? null : input.CustomerSignerEmail.Trim();

        if (input.CustomerAccountId is { } accountId)
        {
            var account = await db.Set<CustomerAccount>()
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    a => a.Id == accountId
                        && a.CustomerId == target.CustomerId
                        && a.Status == CustomerAccountStatuses.Active,
                    cancellationToken);

            if (account is null)
            {
                errors["customerAccountId"] = ["Tài khoản khách hàng được chọn không hợp lệ hoặc chưa kích hoạt."];
            }
            else
            {
                customerName ??= account.ContactName;
                customerEmail ??= account.Email;
            }
        }

        if (string.IsNullOrWhiteSpace(customerName))
        {
            errors["customerSignerName"] = ["Vui lòng nhập họ tên người ký phía Khách hàng."];
        }

        if (string.IsNullOrWhiteSpace(customerEmail) || !MailAddress.TryCreate(customerEmail, out _))
        {
            errors["customerSignerEmail"] = ["Email người ký phía Khách hàng không hợp lệ."];
        }

        if (errors.Count > 0)
        {
            return new(StatusCodes.Status400BadRequest,
                ErrorCode: "signing.validation_failed",
                ErrorMessage: "Thông tin người ký chưa hợp lệ.",
                Errors: errors);
        }

        var normalizedKey = string.IsNullOrWhiteSpace(idempotencyKeyRaw)
            ? Guid.NewGuid().ToString("N")
            : idempotencyKeyRaw.Trim();
        if (normalizedKey.Length > 128)
        {
            return new(StatusCodes.Status400BadRequest,
                ErrorCode: "signing.validation_failed",
                ErrorMessage: "Idempotency-Key tối đa 128 ký tự.");
        }

        var docType = target.DocumentType;
        var now = clock.GetUtcNow();

        EsignSession? createdSession = null;
        OutboxEvent? createdOutbox = null;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await target.Lock(cancellationToken);

            var existingByKey = await db.Set<EsignSession>()
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    s => s.DocumentType == docType
                        && s.DocumentId == target.DocumentId
                        && s.IdempotencyKey == normalizedKey,
                    cancellationToken);

            if (existingByKey is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status200OK, Data: new SendContractForSigningResultDto(
                    Session: ToSummary(existingByKey),
                    DispatchPending: existingByKey.Status == EsignSessionStatuses.PendingSend,
                    Message: "Phiên ký đã được tạo trước đó."));
            }

            var activeExisting = await db.Set<EsignSession>()
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    s => s.DocumentType == docType
                        && s.DocumentId == target.DocumentId
                        && (s.Status == EsignSessionStatuses.PendingSend || s.Status == EsignSessionStatuses.Signing),
                    cancellationToken);

            if (activeExisting is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status409Conflict,
                    ErrorCode: "signing.active_session_exists",
                    ErrorMessage: "Hồ sơ đã có phiên ký điện tử đang hoạt động.");
            }

            if (target.OnCreating is not null
                && await target.OnCreating(now, cancellationToken) is { } blocked)
            {
                await transaction.RollbackAsync(cancellationToken);
                return blocked;
            }

            // Chỉ tạo PDF khi chắc chắn tạo Phiên ký, để gửi lại hoặc bị chặn không để dư tệp trên storage.
            var (pdfFilePath, pdfHash) = await target.PreparePdf(cancellationToken);

            var rounds = new List<EsignSignRoundItem>
            {
                new(
                    Order: 1,
                    Party: EsignSignerParties.Director,
                    SignerName: director!.FullName,
                    SignerEmail: director.Email,
                    SignerUserId: director.UserId,
                    Status: EsignSignRoundStatuses.Pending,
                    SignedAt: null),
                new(
                    Order: 2,
                    Party: EsignSignerParties.Customer,
                    SignerName: customerName!,
                    SignerEmail: customerEmail!,
                    SignerUserId: input.CustomerAccountId,
                    Status: EsignSignRoundStatuses.Pending,
                    SignedAt: null),
            };

            createdSession = new EsignSession
            {
                Id = Guid.NewGuid(),
                DocumentType = docType,
                DocumentId = target.DocumentId,
                PdfFilePath = pdfFilePath,
                PdfHash = pdfHash,
                IdempotencyKey = normalizedKey,
                Status = EsignSessionStatuses.PendingSend,
                SignRounds = JsonSerializer.Serialize(rounds, JsonOptions),
                CreatedBy = currentUserId,
                CreatedAt = now,
            };
            db.Add(createdSession);

            createdOutbox = new OutboxEvent
            {
                Id = Guid.NewGuid(),
                EventType = EsignOutboxEventTypes.CreateTransaction,
                Payload = JsonSerializer.Serialize(new
                {
                    sessionId = createdSession.Id,
                    documentType = docType,
                    documentId = target.DocumentId,
                    documentCode = target.Code,
                }, JsonOptions),
                RelatedEntityType = nameof(EsignSession),
                RelatedEntityId = createdSession.Id,
                Status = OutboxEventStatuses.Pending,
                CreatedAt = now,
            };
            db.Add(createdOutbox);

            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = currentUserId,
                Action = "SendForElectronicSigning",
                EntityType = nameof(EsignSession),
                EntityId = createdSession.Id,
                EntityCode = target.Code,
                StatusAfter = EsignSessionStatuses.PendingSend,
                IpAddress = ipAddress,
                ChangesJson = JsonSerializer.Serialize(new
                {
                    after = new
                    {
                        sessionId = createdSession.Id,
                        documentType = docType,
                        documentId = target.DocumentId,
                        directorUserId = director.UserId,
                        directorEmail = director.Email,
                        customerSignerName = customerName,
                        customerSignerEmail = customerEmail,
                    }
                }, JsonOptions),
                CreatedAt = now,
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // Xóa ChangeTracker để EsignService.StartAsync đọc lại chuỗi jsonb SignRounds chuẩn hóa từ PostgreSQL.
        db.ChangeTracker.Clear();

        // Thử gửi giao dịch ký ngay sau commit; nếu dịch vụ ký đang lỗi hoặc chưa bật, giữ PendingSend + Outbox Pending để tự gửi lại sau.
        var dispatchPending = false;
        try
        {
            await esignService.StartAsync(createdSession!.Id, cancellationToken);
            var outboxRow = await db.Set<OutboxEvent>().SingleAsync(e => e.Id == createdOutbox!.Id, cancellationToken);
            outboxRow.Status = OutboxEventStatuses.Processed;
            outboxRow.LastAttemptAt = clock.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            dispatchPending = true;
            var attemptNow = clock.GetUtcNow();
            var outboxRow = await db.Set<OutboxEvent>().SingleAsync(e => e.Id == createdOutbox!.Id, cancellationToken);
            outboxRow.RetryCount += 1;
            outboxRow.LastAttemptAt = attemptNow;

            var sessionRow = await db.Set<EsignSession>().SingleAsync(s => s.Id == createdSession!.Id, cancellationToken);
            sessionRow.RetryCount += 1;
            sessionRow.FailureReason = ex.Message;
            sessionRow.UpdatedAt = attemptNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        var latest = await db.Set<EsignSession>()
            .AsNoTracking()
            .SingleAsync(s => s.Id == createdSession!.Id, cancellationToken);

        return new(StatusCodes.Status201Created, Data: new SendContractForSigningResultDto(
            Session: ToSummary(latest),
            DispatchPending: dispatchPending,
            Message: dispatchPending
                ? target.DispatchPendingMessage
                : "Đã gửi hồ sơ sang dịch vụ ký điện tử thành công."));
    }

    internal async Task<IReadOnlyList<SigningDirectorCandidateDto>> LoadDirectorCandidatesAsync(CancellationToken cancellationToken)
    {
        var directorRoles = await db.Set<Role>()
            .AsNoTracking()
            .Where(r => r.Code == RoleCodes.GiamDoc)
            .Select(r => new { r.Id, r.Code, r.Name })
            .ToListAsync(cancellationToken);

        var roleIds = directorRoles.Select(r => r.Id).ToHashSet();
        var roleById = directorRoles.ToDictionary(r => r.Id);

        var users = await db.Set<User>()
            .AsNoTracking()
            .Where(u => u.Status == UserStatuses.Active && roleIds.Contains(u.RoleId))
            .OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName, u.Email, u.RoleId })
            .ToListAsync(cancellationToken);

        return users
            .Where(u => !string.IsNullOrWhiteSpace(u.Email))
            .Select(u => new SigningDirectorCandidateDto(
                UserId: u.Id,
                FullName: u.FullName,
                Email: u.Email,
                RoleCode: roleById[u.RoleId].Code,
                RoleName: roleById[u.RoleId].Name))
            .ToList();
    }

    internal async Task<IReadOnlyList<SigningCustomerCandidateDto>> LoadCustomerCandidatesAsync(
        Guid customerId,
        CancellationToken cancellationToken)
    {
        var accounts = await db.Set<CustomerAccount>()
            .AsNoTracking()
            .Where(a => a.CustomerId == customerId && a.Status == CustomerAccountStatuses.Active)
            .OrderBy(a => a.ContactName)
            .Select(a => new SigningCustomerCandidateDto(
                a.Id,
                a.ContactName,
                a.Email,
                "CustomerAccount"))
            .ToListAsync(cancellationToken);

        var candidates = new List<SigningCustomerCandidateDto>(accounts);

        var customer = await db.Set<Customer>()
            .AsNoTracking()
            .Where(c => c.Id == customerId)
            .Select(c => new { c.Representative, c.ContactPerson, c.Email })
            .SingleOrDefaultAsync(cancellationToken);

        if (customer is not null && !string.IsNullOrWhiteSpace(customer.Email))
        {
            var alreadyIncluded = candidates.Any(c =>
                string.Equals(c.Email, customer.Email, StringComparison.OrdinalIgnoreCase));
            if (!alreadyIncluded)
            {
                candidates.Add(new SigningCustomerCandidateDto(
                    CustomerAccountId: null,
                    FullName: !string.IsNullOrWhiteSpace(customer.Representative) ? customer.Representative : customer.ContactPerson,
                    Email: customer.Email,
                    Source: "CustomerProfile"));
            }
        }

        return candidates;
    }

    private async Task<(string PdfFilePath, string PdfHash)> PreparePdfAsync(Contract contract, CancellationToken cancellationToken)
    {
        var attachment = ResolvePdfAttachment(contract);
        if (attachment is not null)
        {
            await using var existing = storage.OpenRead(attachment.StoragePath);
            if (existing is not null)
            {
                var header = new byte[5];
                if (await existing.ReadAtLeastAsync(header, header.Length, false, cancellationToken) == header.Length
                    && header.AsSpan().SequenceEqual("%PDF-"u8))
                {
                    existing.Position = 0;
                    var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(existing, cancellationToken));
                    return (attachment.StoragePath, hash);
                }
            }
        }

        // Nếu hợp đồng chưa có file PDF đính kèm hợp lệ trên storage, sinh PDF tóm tắt cố định cho phiên ký.
        var fileId = Guid.NewGuid();
        var pdfBytes = BuildSummaryPdf(contract.Code, contract.Name);
        await using var stream = new MemoryStream(pdfBytes);
        var formFile = new FormFile(stream, 0, pdfBytes.Length, "file", $"{contract.Code}.pdf")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf",
        };
        var stored = await storage.SaveAsync(fileId, formFile, cancellationToken);
        return (stored.StoragePath, stored.ChecksumSha256);
    }

    private static StoredAttachment? ResolvePdfAttachment(Contract contract) =>
        StoredAttachments.FromJson(contract.Attachments)
            .FirstOrDefault(a =>
                string.Equals(a.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase)
                || a.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));

    private static byte[] BuildSummaryPdf(string code, string name)
    {
        var safeText = $"{code} - {name}".Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        var content = $"BT /F1 12 Tf 50 750 Td ({safeText}) Tj ET";
        var objects = new[]
        {
            "1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n",
            "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj\n",
            "3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >> endobj\n",
            $"4 0 obj << /Length {Encoding.ASCII.GetByteCount(content)} >> stream\n{content}\nendstream endobj\n",
            "5 0 obj << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> endobj\n"
        };

        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int> { 0 };
        foreach (var obj in objects)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(sb.ToString()));
            sb.Append(obj);
        }
        var xrefPos = Encoding.ASCII.GetByteCount(sb.ToString());
        sb.Append($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++)
        {
            sb.Append($"{offsets[i]:D10} 00000 n \n");
        }
        sb.Append($"trailer << /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    private static string ResolveDocumentType(Contract contract) =>
        contract.IsAddendum ? "Addendum" : "Contract";

    internal static bool IsActiveSession(EsignSession session) =>
        session.Status is EsignSessionStatuses.PendingSend or EsignSessionStatuses.Signing;

    internal static EsignSessionSummaryDto ToSummary(EsignSession session)
    {
        var rounds = string.IsNullOrWhiteSpace(session.SignRounds)
            ? []
            : (JsonSerializer.Deserialize<List<EsignSignRoundItem>>(session.SignRounds, JsonOptions) ?? [])
                .OrderBy(r => r.Order)
                .Select(r => new ContractSigningRoundDto(
                    r.Order,
                    r.Party,
                    r.SignerName,
                    r.SignerEmail,
                    r.SignerUserId,
                    r.Status,
                    r.SignedAt,
                    r.Note))
                .ToList();

        return new EsignSessionSummaryDto(
            Id: session.Id,
            DocumentType: session.DocumentType,
            DocumentId: session.DocumentId,
            PdfFilePath: session.PdfFilePath,
            PdfHash: session.PdfHash,
            ExternalTransactionId: session.ExternalTransactionId,
            Status: session.Status,
            FailureReason: session.FailureReason,
            RetryCount: session.RetryCount,
            CreatedAt: session.CreatedAt,
            UpdatedAt: session.UpdatedAt,
            Rounds: rounds);
    }
}
