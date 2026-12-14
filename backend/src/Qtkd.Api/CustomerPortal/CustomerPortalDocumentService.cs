using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.CustomerPortal;

public static class PortalDocumentTypes
{
    public const string Contract = "Contract";
    public const string Addendum = "Addendum";
    public const string ProductionPeriod = "ProductionPeriod";
    public const string PaymentSheet = "PaymentSheet";

    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim().ToLowerInvariant() switch
        {
            "contract" => Contract,
            "addendum" => Addendum,
            "productionperiod" or "production-period" => ProductionPeriod,
            "paymentsheet" or "payment-sheet" => PaymentSheet,
            _ => null
        };
    }

    public static bool IsSupportedInSprint3(string documentType) =>
        documentType is Contract or Addendum;
}

public static class PortalPendingActions
{
    public const string Confirm = "Confirm";
    public const string Feedback = "Feedback";
    public const string Sign = "Sign";
}

public static class PortalFeedbackTypes
{
    public const string InfoCorrection = "InfoCorrection";
    public const string TermsClarification = "TermsClarification";
    public const string PriceOrValue = "PriceOrValue";
    public const string AttachmentIssue = "AttachmentIssue";
    public const string Other = "Other";

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [InfoCorrection] = "Đề nghị chỉnh sửa thông tin",
        [TermsClarification] = "Yêu cầu làm rõ điều khoản",
        [PriceOrValue] = "Đề nghị kiểm tra giá trị / thanh toán",
        [AttachmentIssue] = "Vấn đề về tệp đính kèm",
        [Other] = "Ý kiến khác"
    };
}

public record PortalPendingAttachmentDto(
    Guid Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset UploadedAt);

public record PortalPendingDocumentItemDto(
    string DocumentType,
    Guid DocumentId,
    string DocumentCode,
    string Title,
    string ContractStatus,
    string Status,
    DateTimeOffset SentAt,
    DateTimeOffset? DueDate,
    int Version,
    int ContentVersion,
    List<string> AllowedActions,
    Guid? ParentContractId,
    string? ParentContractCode);

public record PortalPendingDocumentListDto(
    List<PortalPendingDocumentItemDto> Items,
    int TotalCount);

public record PortalFeedbackItemDto(
    Guid Id,
    string RequestCode,
    string DocumentType,
    Guid? DocumentId,
    string? DocumentCode,
    string? DocumentTitle,
    string FeedbackType,
    string? Reason,
    string Content,
    string Status,
    DateTimeOffset CreatedAt,
    List<PortalPendingAttachmentDto> Attachments);

public record PortalFeedbackListDto(
    List<PortalFeedbackItemDto> Items,
    int TotalCount);

public record PortalPendingDocumentDetailDto(
    string DocumentType,
    Guid DocumentId,
    string DocumentCode,
    string Title,
    string ContractStatus,
    string CustomerConfirmationStatus,
    string Status,
    int Version,
    int ContentVersion,
    DateTimeOffset SentAt,
    DateTimeOffset? DueDate,
    DateTimeOffset? EffectiveDate,
    DateTimeOffset? ExpiryDate,
    decimal? ContractValue,
    string Currency,
    string? PaymentTerms,
    string? ServiceTerms,
    string? ChangeTypes,
    Guid? ParentContractId,
    string? ParentContractCode,
    string? ParentContractName,
    string? OwnerName,
    List<PortalPendingAttachmentDto> Attachments,
    List<string> AllowedActions,
    List<PortalFeedbackItemDto> FeedbackHistory);

public record ConfirmDocumentInput(
    int ExpectedVersion,
    int ContentVersion,
    string? Note);

public record ConfirmDocumentResponse(
    string DocumentType,
    Guid DocumentId,
    string DocumentCode,
    Guid ConfirmedBy,
    DateTimeOffset ConfirmedAt,
    int ConfirmedVersion,
    string Result,
    string NextStep);

public record SubmitFeedbackInput(
    string? FeedbackType,
    string? TargetSection,
    string? Content,
    int ExpectedVersion,
    int ContentVersion,
    IReadOnlyList<IFormFile>? Files);

public record SubmitFeedbackResponse(
    Guid Id,
    string RequestCode,
    string Status,
    string DocumentType,
    Guid DocumentId,
    string DocumentCode,
    string FeedbackType,
    string? TargetSection,
    string Content,
    DateTimeOffset CreatedAt,
    List<PortalPendingAttachmentDto> Attachments);

public record PortalOperationResult<T>(
    int StatusCode,
    T? Data = default,
    string? RawJson = null,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    Dictionary<string, string[]>? Errors = null);

public record PortalAttachmentDownload(
    Stream Stream,
    string ContentType,
    string FileName);

/// <summary>
/// Dịch vụ xử lý Hồ sơ chờ khách hàng xử lý, Xác nhận hồ sơ và Phản hồi / đề nghị chỉnh sửa trên Cổng khách hàng
/// (UC-52, UC-53, UC-54; PB-53, PB-54, PB-55; TASK-69).
/// Phạm vi Sprint 3 áp dụng cho Hợp đồng và Phụ lục; Sản lượng và Bảng thanh toán triển khai ở Sprint 4.
/// </summary>
public sealed class CustomerPortalDocumentService(
    AppDbContext db,
    IAttachmentStorage storage)
{
    public const string DocumentFeedbackRequestType = "DocumentFeedback";
    public const string SubmittedStatus = "Submitted";
    private const string ConfirmActionType = "ConfirmDocument";
    private const string FeedbackActionType = "SubmitDocumentFeedback";
    private const int MaxFeedbackContentLength = 4000;
    private const int MaxTargetSectionLength = 200;
    private const int MaxFeedbackTypeLength = 100;
    private const int MaxConfirmNoteLength = 1000;

    private static readonly JsonSerializerOptions CamelCaseJson = new(JsonSerializerDefaults.Web);

    public async Task<PortalPendingDocumentListDto> ListPendingAsync(
        Guid customerId,
        Guid customerAccountId,
        string customerEmail,
        string? documentTypeFilter,
        string? actionTypeFilter,
        CancellationToken cancellationToken)
    {
        var normalizedDocType = PortalDocumentTypes.Normalize(documentTypeFilter);
        if (!string.IsNullOrWhiteSpace(documentTypeFilter)
            && (normalizedDocType is null || !PortalDocumentTypes.IsSupportedInSprint3(normalizedDocType)))
        {
            return new PortalPendingDocumentListDto([], 0);
        }

        var contractsQuery = db.Set<Contract>()
            .AsNoTracking()
            .Where(c => c.CustomerId == customerId
                && (c.Status == ContractStatus.Approved || c.Status == ContractStatus.Active));

        if (normalizedDocType == PortalDocumentTypes.Contract)
        {
            contractsQuery = contractsQuery.Where(c => !c.IsAddendum);
        }
        else if (normalizedDocType == PortalDocumentTypes.Addendum)
        {
            contractsQuery = contractsQuery.Where(c => c.IsAddendum);
        }

        var candidateContracts = await contractsQuery.ToListAsync(cancellationToken);
        if (candidateContracts.Count == 0)
        {
            return new PortalPendingDocumentListDto([], 0);
        }

        var contractIds = candidateContracts.Select(c => c.Id).ToList();

        // Loại bỏ các Hợp đồng/Phụ lục đã ký điện tử hoàn tất (Signed) khỏi danh sách chờ xử lý.
        var signedContractIds = (await db.Set<EsignSession>()
            .AsNoTracking()
            .Where(s => contractIds.Contains(s.DocumentId)
                && (s.DocumentType == PortalDocumentTypes.Contract || s.DocumentType == PortalDocumentTypes.Addendum)
                && s.Status == "Signed")
            .Select(s => s.DocumentId)
            .Distinct()
            .ToListAsync(cancellationToken))
            .ToHashSet();

        // Kiểm tra các Phiên ký đang chạy ở lượt Khách hàng (ADR 0015) nếu có dữ liệu ký điện tử.
        var activeSignSessions = await db.Set<EsignSession>()
            .AsNoTracking()
            .Where(s => contractIds.Contains(s.DocumentId)
                && (s.DocumentType == PortalDocumentTypes.Contract || s.DocumentType == PortalDocumentTypes.Addendum)
                && (s.Status == "InProgress" || s.Status == "Signing"))
            .ToListAsync(cancellationToken);

        var signingByDocId = new Dictionary<Guid, DateTimeOffset?>();
        foreach (var session in activeSignSessions)
        {
            if (TryMatchCustomerSignRound(session.SignRounds, customerAccountId, customerEmail, out var expiresAt))
            {
                signingByDocId[session.DocumentId] = expiresAt;
            }
        }

        // Lấy mã Hợp đồng gốc cho các Phụ lục.
        var parentIds = candidateContracts
            .Where(c => c.ParentContractId.HasValue)
            .Select(c => c.ParentContractId!.Value)
            .Distinct()
            .ToList();

        var parentCodes = parentIds.Count > 0
            ? await db.Set<Contract>()
                .AsNoTracking()
                .Where(c => parentIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.Code, cancellationToken)
            : new Dictionary<Guid, string>();

        var items = new List<PortalPendingDocumentItemDto>();
        foreach (var contract in candidateContracts)
        {
            if (signedContractIds.Contains(contract.Id))
            {
                continue;
            }

            var isPendingConfirmation = contract.CustomerConfirmationStatus == CustomerConfirmationStatus.PendingConfirmation;
            var isWaitingCustomerSign = signingByDocId.TryGetValue(contract.Id, out var signExpiresAt);

            if (!isPendingConfirmation && !isWaitingCustomerSign)
            {
                continue;
            }

            var actions = new List<string>();
            if (isPendingConfirmation)
            {
                actions.Add(PortalPendingActions.Confirm);
            }

            if (isWaitingCustomerSign)
            {
                actions.Add(PortalPendingActions.Sign);
            }

            actions.Add(PortalPendingActions.Feedback);

            if (!string.IsNullOrWhiteSpace(actionTypeFilter)
                && !actions.Any(a => string.Equals(a, actionTypeFilter.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var docType = contract.IsAddendum ? PortalDocumentTypes.Addendum : PortalDocumentTypes.Contract;
            var pendingStatus = isPendingConfirmation ? "PendingConfirmation" : "WaitingCustomerSign";
            var sentAt = contract.ConfirmationSentAt ?? contract.UpdatedAt ?? contract.CreatedAt;
            var dueDate = isPendingConfirmation ? contract.ConfirmationDueAt : signExpiresAt;

            parentCodes.TryGetValue(contract.ParentContractId ?? Guid.Empty, out var parentCode);

            items.Add(new PortalPendingDocumentItemDto(
                DocumentType: docType,
                DocumentId: contract.Id,
                DocumentCode: contract.Code,
                Title: contract.Name,
                ContractStatus: contract.Status.ToString(),
                Status: pendingStatus,
                SentAt: sentAt,
                DueDate: dueDate,
                Version: contract.Version,
                ContentVersion: contract.ContentVersion,
                AllowedActions: actions,
                ParentContractId: contract.ParentContractId,
                ParentContractCode: parentCode));
        }

        // Sắp xếp theo hạn xử lý tăng dần (có hạn lên trước), sau đó ngày gửi mới nhất.
        var sorted = items
            .OrderBy(i => i.DueDate.HasValue ? 0 : 1)
            .ThenBy(i => i.DueDate)
            .ThenByDescending(i => i.SentAt)
            .ThenBy(i => i.DocumentCode, StringComparer.Ordinal)
            .ToList();

        return new PortalPendingDocumentListDto(sorted, sorted.Count);
    }

    public async Task<PortalOperationResult<PortalPendingDocumentDetailDto>> GetPendingDetailAsync(
        Guid customerId,
        Guid customerAccountId,
        string customerEmail,
        string documentTypeRaw,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        var normalizedDocType = PortalDocumentTypes.Normalize(documentTypeRaw);
        if (normalizedDocType is null)
        {
            return new(StatusCodes.Status400BadRequest, ErrorCode: "customer_portal.invalid_document_type",
                ErrorMessage: "Loại hồ sơ không hợp lệ.");
        }

        if (!PortalDocumentTypes.IsSupportedInSprint3(normalizedDocType))
        {
            return new(StatusCodes.Status400BadRequest, ErrorCode: "customer_portal.unsupported_document_type",
                ErrorMessage: "Hiện tại Cổng khách hàng mới hỗ trợ xử lý Hợp đồng và Phụ lục.");
        }

        var expectAddendum = normalizedDocType == PortalDocumentTypes.Addendum;

        var contract = await db.Set<Contract>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                c => c.Id == documentId && c.CustomerId == customerId && c.IsAddendum == expectAddendum,
                cancellationToken);

        if (contract is null)
        {
            return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.document_not_found",
                ErrorMessage: "Hồ sơ không tồn tại hoặc không thuộc quyền truy cập của quý khách.");
        }

        var (isPendingConfirmation, isWaitingCustomerSign, signExpiresAt) =
            await EvaluatePendingStateAsync(contract, customerAccountId, customerEmail, cancellationToken);

        if (!isPendingConfirmation && !isWaitingCustomerSign)
        {
            return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.document_not_pending",
                ErrorMessage: "Hồ sơ đã được xử lý, thu hồi hoặc không còn ở trạng thái chờ khách hàng xử lý.");
        }

        var actions = new List<string>();
        if (isPendingConfirmation) actions.Add(PortalPendingActions.Confirm);
        if (isWaitingCustomerSign) actions.Add(PortalPendingActions.Sign);
        actions.Add(PortalPendingActions.Feedback);

        string? parentCode = null;
        string? parentName = null;
        if (contract.ParentContractId.HasValue)
        {
            var parent = await db.Set<Contract>()
                .AsNoTracking()
                .Where(c => c.Id == contract.ParentContractId.Value)
                .Select(c => new { c.Code, c.Name })
                .SingleOrDefaultAsync(cancellationToken);
            parentCode = parent?.Code;
            parentName = parent?.Name;
        }

        var ownerName = await db.Set<User>()
            .AsNoTracking()
            .Where(u => u.Id == contract.CreatedBy)
            .Select(u => u.FullName)
            .SingleOrDefaultAsync(cancellationToken);

        var customerVisibleAttachments = StoredAttachments.FromJson(contract.Attachments)
            .Where(AttachmentVisibilities.IsCustomerVisible)
            .Select(ToAttachmentDto)
            .ToList();

        var feedbacks = await LoadFeedbackHistoryForDocumentAsync(customerId, normalizedDocType, contract.Id, contract.Code, contract.Name, cancellationToken);

        var pendingStatus = isPendingConfirmation ? "PendingConfirmation" : "WaitingCustomerSign";
        var sentAt = contract.ConfirmationSentAt ?? contract.UpdatedAt ?? contract.CreatedAt;
        var dueDate = isPendingConfirmation ? contract.ConfirmationDueAt : signExpiresAt;

        var detail = new PortalPendingDocumentDetailDto(
            DocumentType: normalizedDocType,
            DocumentId: contract.Id,
            DocumentCode: contract.Code,
            Title: contract.Name,
            ContractStatus: contract.Status.ToString(),
            CustomerConfirmationStatus: contract.CustomerConfirmationStatus.ToString(),
            Status: pendingStatus,
            Version: contract.Version,
            ContentVersion: contract.ContentVersion,
            SentAt: sentAt,
            DueDate: dueDate,
            EffectiveDate: contract.EffectiveDate,
            ExpiryDate: contract.ExpiryDate,
            ContractValue: contract.ContractValue,
            Currency: contract.Currency,
            PaymentTerms: contract.PaymentTerms,
            ServiceTerms: contract.ServiceTerms,
            ChangeTypes: contract.ChangeTypes,
            ParentContractId: contract.ParentContractId,
            ParentContractCode: parentCode,
            ParentContractName: parentName,
            OwnerName: ownerName,
            Attachments: customerVisibleAttachments,
            AllowedActions: actions,
            FeedbackHistory: feedbacks);

        return new(StatusCodes.Status200OK, Data: detail);
    }

    public async Task<PortalOperationResult<PortalAttachmentDownload>> OpenPendingAttachmentAsync(
        Guid customerId,
        Guid customerAccountId,
        string customerEmail,
        string documentTypeRaw,
        Guid documentId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var normalizedDocType = PortalDocumentTypes.Normalize(documentTypeRaw);
        if (normalizedDocType is null || !PortalDocumentTypes.IsSupportedInSprint3(normalizedDocType))
        {
            return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tệp đính kèm không còn khả dụng.");
        }

        var expectAddendum = normalizedDocType == PortalDocumentTypes.Addendum;

        var contract = await db.Set<Contract>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                c => c.Id == documentId && c.CustomerId == customerId && c.IsAddendum == expectAddendum,
                cancellationToken);

        if (contract is null)
        {
            return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tệp đính kèm không còn khả dụng.");
        }

        var (isPendingConfirmation, isWaitingCustomerSign, _) =
            await EvaluatePendingStateAsync(contract, customerAccountId, customerEmail, cancellationToken);

        if (!isPendingConfirmation && !isWaitingCustomerSign)
        {
            return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tệp đính kèm không còn khả dụng.");
        }

        var attachment = StoredAttachments.FromJson(contract.Attachments)
            .SingleOrDefault(a => a.Id == attachmentId && AttachmentVisibilities.IsCustomerVisible(a));

        if (attachment is null)
        {
            return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tệp đính kèm không còn khả dụng.");
        }

        var stream = storage.OpenRead(attachment.StoragePath);
        if (stream is null)
        {
            return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tệp đính kèm không còn khả dụng.");
        }

        return new(StatusCodes.Status200OK, Data: new PortalAttachmentDownload(
            stream,
            string.IsNullOrWhiteSpace(attachment.ContentType) ? "application/octet-stream" : attachment.ContentType,
            attachment.FileName));
    }

    public async Task<PortalOperationResult<ConfirmDocumentResponse>> ConfirmAsync(
        Guid customerId,
        Guid customerAccountId,
        string? ipAddress,
        string documentTypeRaw,
        Guid documentId,
        string? idempotencyKeyRaw,
        ConfirmDocumentInput input,
        CancellationToken cancellationToken)
    {
        var normalizedDocType = PortalDocumentTypes.Normalize(documentTypeRaw);
        if (normalizedDocType is null)
        {
            return new(StatusCodes.Status400BadRequest, ErrorCode: "customer_portal.invalid_document_type",
                ErrorMessage: "Loại hồ sơ không hợp lệ.");
        }

        if (!PortalDocumentTypes.IsSupportedInSprint3(normalizedDocType))
        {
            return new(StatusCodes.Status400BadRequest, ErrorCode: "customer_portal.unsupported_document_type",
                ErrorMessage: "Hiện tại Cổng khách hàng mới hỗ trợ xác nhận Hợp đồng và Phụ lục.");
        }

        var idempotencyKey = idempotencyKeyRaw?.Trim();
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            errors["idempotencyKey"] = ["Thiếu khóa chống gửi trùng (Idempotency-Key)."];
        }
        else if (idempotencyKey.Length > 128)
        {
            errors["idempotencyKey"] = ["Khóa chống gửi trùng tối đa 128 ký tự."];
        }

        if (input.ExpectedVersion < 1)
        {
            errors["expectedVersion"] = ["Phiên bản hồ sơ không hợp lệ."];
        }

        if (input.ContentVersion < 1)
        {
            errors["contentVersion"] = ["Phiên bản nội dung hồ sơ không hợp lệ."];
        }

        var note = input.Note?.Trim();
        if (note is not null && note.Length > MaxConfirmNoteLength)
        {
            errors["note"] = [$"Ghi chú tối đa {MaxConfirmNoteLength} ký tự."];
        }

        if (errors.Count > 0)
        {
            return new(StatusCodes.Status400BadRequest, ErrorCode: "customer_portal.validation_failed",
                ErrorMessage: "Thông tin xác nhận không hợp lệ.", Errors: errors);
        }

        var requestHash = ComputeSha256(
            $"{ConfirmActionType}|{normalizedDocType}|{documentId:N}|{input.ExpectedVersion}|{input.ContentVersion}|{note ?? string.Empty}");

        var existingKey = await FindIdempotencyKeyAsync(customerAccountId, idempotencyKey!, cancellationToken);
        if (existingKey is not null)
        {
            return ResolveExistingIdempotency<ConfirmDocumentResponse>(existingKey, requestHash);
        }

        var expectAddendum = normalizedDocType == PortalDocumentTypes.Addendum;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var contract = await db.Set<Contract>()
                .SingleOrDefaultAsync(
                    c => c.Id == documentId && c.CustomerId == customerId && c.IsAddendum == expectAddendum,
                    cancellationToken);

            if (contract is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.document_not_found",
                    ErrorMessage: "Hồ sơ không tồn tại hoặc không thuộc quyền truy cập của quý khách.");
            }

            if (contract.Status is not (ContractStatus.Approved or ContractStatus.Active))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.document_not_confirmable",
                    ErrorMessage: "Hồ sơ không ở trạng thái cho phép khách hàng xác nhận.");
            }

            if (contract.CustomerConfirmationStatus == CustomerConfirmationStatus.FeedbackSubmitted)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.feedback_pending",
                    ErrorMessage: "Hồ sơ đang có phản hồi đề nghị chỉnh sửa chưa được xử lý, chưa thể xác nhận.");
            }

            if (contract.CustomerConfirmationStatus != CustomerConfirmationStatus.PendingConfirmation)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.document_not_confirmable",
                    ErrorMessage: "Hồ sơ đã được xác nhận hoặc không còn chờ phản hồi.");
            }

            var isAlreadySigned = await db.Set<EsignSession>()
                .AsNoTracking()
                .AnyAsync(
                    s => s.DocumentId == contract.Id
                        && s.DocumentType == normalizedDocType
                        && s.Status == "Signed",
                    cancellationToken);

            if (isAlreadySigned)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.document_not_confirmable",
                    ErrorMessage: "Hồ sơ đã hoàn tất ký điện tử.");
            }

            if (contract.Version != input.ExpectedVersion || contract.ContentVersion != input.ContentVersion)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.version_mismatch",
                    ErrorMessage: "Hồ sơ đã thay đổi phiên bản. Vui lòng tải lại trước khi xác nhận.");
            }

            var now = DateTimeOffset.UtcNow;
            var statusBefore = contract.CustomerConfirmationStatus.ToString();

            contract.CustomerConfirmationStatus = CustomerConfirmationStatus.Confirmed;
            contract.ConfirmedBy = customerAccountId;
            contract.ConfirmedAt = now;
            contract.ConfirmedVersion = contract.ContentVersion;
            contract.Version += 1;
            contract.UpdatedAt = now;

            var response = new ConfirmDocumentResponse(
                DocumentType: normalizedDocType,
                DocumentId: contract.Id,
                DocumentCode: contract.Code,
                ConfirmedBy: customerAccountId,
                ConfirmedAt: now,
                ConfirmedVersion: contract.ContentVersion,
                Result: "Confirmed",
                NextStep: "Đã ghi nhận xác nhận. Bộ phận Kinh doanh sẽ tiếp tục quy trình ký điện tử.");

            var responseJson = JsonSerializer.Serialize(response, CamelCaseJson);

            db.Add(new CustomerPortalIdempotencyKey
            {
                Id = Guid.NewGuid(),
                CustomerAccountId = customerAccountId,
                IdempotencyKey = idempotencyKey!,
                ActionType = ConfirmActionType,
                RequestHash = requestHash,
                StatusCode = StatusCodes.Status200OK,
                ResponseJson = responseJson,
                CreatedAt = now
            });

            var docLabel = expectAddendum ? "Phụ lục" : "Hợp đồng";

            db.Add(new Notification
            {
                Id = Guid.NewGuid(),
                RecipientUserId = contract.CreatedBy,
                Title = $"Khách hàng đã xác nhận {docLabel} {contract.Code}",
                Message = $"Khách hàng đã xác nhận nội dung phiên bản v{contract.ContentVersion} của {docLabel} {contract.Code}. Hồ sơ sẵn sàng chuyển bước ký điện tử.",
                NotificationType = "DocumentConfirmed",
                RelatedEntityType = normalizedDocType,
                RelatedEntityId = contract.Id,
                CreatedAt = now
            });

            db.Add(new OutboxEvent
            {
                Id = Guid.NewGuid(),
                EventType = "DocumentConfirmed",
                Payload = JsonSerializer.Serialize(new
                {
                    documentType = normalizedDocType,
                    documentId = contract.Id,
                    documentCode = contract.Code,
                    customerId,
                    customerAccountId,
                    confirmedVersion = contract.ContentVersion,
                    confirmedAt = now,
                    recipientUserId = contract.CreatedBy
                }, CamelCaseJson),
                RelatedEntityType = normalizedDocType,
                RelatedEntityId = contract.Id,
                Status = "Pending",
                CreatedAt = now
            });

            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                CustomerAccountId = customerAccountId,
                Action = ConfirmActionType,
                EntityType = normalizedDocType,
                EntityId = contract.Id,
                EntityCode = contract.Code,
                StatusBefore = statusBefore,
                StatusAfter = CustomerConfirmationStatus.Confirmed.ToString(),
                Note = note,
                IpAddress = ipAddress,
                ChangesJson = JsonSerializer.Serialize(new
                {
                    before = new { customerConfirmationStatus = statusBefore },
                    after = new
                    {
                        customerConfirmationStatus = CustomerConfirmationStatus.Confirmed.ToString(),
                        confirmedBy = customerAccountId,
                        confirmedAt = now,
                        confirmedVersion = contract.ContentVersion
                    }
                }, CamelCaseJson),
                CreatedAt = now
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new(StatusCodes.Status200OK, Data: response);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.concurrency_conflict",
                ErrorMessage: "Hồ sơ vừa được cập nhật đồng thời. Vui lòng tải lại.");
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();

            var racedKey = await FindIdempotencyKeyAsync(customerAccountId, idempotencyKey!, cancellationToken);
            if (racedKey is not null)
            {
                return ResolveExistingIdempotency<ConfirmDocumentResponse>(racedKey, requestHash);
            }

            return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.concurrency_conflict",
                ErrorMessage: "Yêu cầu đang được xử lý đồng thời. Vui lòng tải lại.");
        }
    }

    public async Task<PortalOperationResult<SubmitFeedbackResponse>> SubmitFeedbackAsync(
        Guid customerId,
        Guid customerAccountId,
        string customerEmail,
        string? ipAddress,
        string documentTypeRaw,
        Guid documentId,
        string? idempotencyKeyRaw,
        SubmitFeedbackInput input,
        CancellationToken cancellationToken)
    {
        var normalizedDocType = PortalDocumentTypes.Normalize(documentTypeRaw);
        if (normalizedDocType is null)
        {
            return new(StatusCodes.Status400BadRequest, ErrorCode: "customer_portal.invalid_document_type",
                ErrorMessage: "Loại hồ sơ không hợp lệ.");
        }

        if (!PortalDocumentTypes.IsSupportedInSprint3(normalizedDocType))
        {
            return new(StatusCodes.Status400BadRequest, ErrorCode: "customer_portal.unsupported_document_type",
                ErrorMessage: "Hiện tại Cổng khách hàng mới hỗ trợ phản hồi cho Hợp đồng và Phụ lục.");
        }

        var idempotencyKey = idempotencyKeyRaw?.Trim();
        var feedbackType = input.FeedbackType?.Trim();
        var targetSection = input.TargetSection?.Trim();
        var content = input.Content?.Trim();
        var files = input.Files ?? [];

        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            errors["idempotencyKey"] = ["Thiếu khóa chống gửi trùng (Idempotency-Key)."];
        }
        else if (idempotencyKey.Length > 128)
        {
            errors["idempotencyKey"] = ["Khóa chống gửi trùng tối đa 128 ký tự."];
        }

        if (string.IsNullOrWhiteSpace(feedbackType))
        {
            errors["feedbackType"] = ["Vui lòng chọn loại phản hồi."];
        }
        else if (feedbackType.Length > MaxFeedbackTypeLength)
        {
            errors["feedbackType"] = [$"Loại phản hồi tối đa {MaxFeedbackTypeLength} ký tự."];
        }
        else if (!PortalFeedbackTypes.Labels.ContainsKey(feedbackType))
        {
            errors["feedbackType"] = ["Loại phản hồi không nằm trong danh mục cho phép."];
        }

        if (targetSection is not null && targetSection.Length > MaxTargetSectionLength)
        {
            errors["targetSection"] = [$"Mục cần chỉnh sửa tối đa {MaxTargetSectionLength} ký tự."];
        }

        if (string.IsNullOrWhiteSpace(content))
        {
            errors["content"] = ["Vui lòng nhập nội dung phản hồi hoặc lý do đề nghị chỉnh sửa."];
        }
        else if (content.Length > MaxFeedbackContentLength)
        {
            errors["content"] = [$"Nội dung phản hồi tối đa {MaxFeedbackContentLength} ký tự."];
        }

        if (input.ExpectedVersion < 1)
        {
            errors["expectedVersion"] = ["Phiên bản hồ sơ không hợp lệ."];
        }

        if (input.ContentVersion < 1)
        {
            errors["contentVersion"] = ["Phiên bản nội dung hồ sơ không hợp lệ."];
        }

        ValidateFeedbackFiles(files, errors);

        if (errors.Count > 0)
        {
            return new(StatusCodes.Status400BadRequest, ErrorCode: "customer_portal.validation_failed",
                ErrorMessage: "Thông tin phản hồi không hợp lệ.", Errors: errors);
        }

        var filesFingerprint = await ComputeFilesFingerprintAsync(files, cancellationToken);
        var requestHash = ComputeSha256(
            $"{FeedbackActionType}|{normalizedDocType}|{documentId:N}|{feedbackType}|{targetSection ?? string.Empty}|{content}|{input.ExpectedVersion}|{input.ContentVersion}|{filesFingerprint}");

        var existingKey = await FindIdempotencyKeyAsync(customerAccountId, idempotencyKey!, cancellationToken);
        if (existingKey is not null)
        {
            return ResolveExistingIdempotency<SubmitFeedbackResponse>(existingKey, requestHash);
        }

        var expectAddendum = normalizedDocType == PortalDocumentTypes.Addendum;

        // Kiểm tra trước điều kiện hồ sơ để không ghi tệp rác lên đĩa nếu hồ sơ không hợp lệ.
        var precheckContract = await db.Set<Contract>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                c => c.Id == documentId && c.CustomerId == customerId && c.IsAddendum == expectAddendum,
                cancellationToken);

        if (precheckContract is null)
        {
            return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.document_not_found",
                ErrorMessage: "Hồ sơ không tồn tại hoặc không thuộc quyền truy cập của quý khách.");
        }

        var (prePendingConfirmation, preWaitingSign, _) =
            await EvaluatePendingStateAsync(precheckContract, customerAccountId, customerEmail, cancellationToken);

        if (!prePendingConfirmation && !preWaitingSign)
        {
            return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.document_not_feedbackable",
                ErrorMessage: "Hồ sơ không còn ở trạng thái chờ khách hàng xử lý để gửi phản hồi.");
        }

        if (precheckContract.Version != input.ExpectedVersion || precheckContract.ContentVersion != input.ContentVersion)
        {
            return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.version_mismatch",
                ErrorMessage: "Hồ sơ đã thay đổi phiên bản. Vui lòng tải lại trước khi gửi phản hồi.");
        }

        var now = DateTimeOffset.UtcNow;
        var savedAttachments = new List<StoredAttachment>();

        try
        {
            foreach (var file in files)
            {
                var attachmentId = Guid.NewGuid();
                var stored = await storage.SaveAsync(attachmentId, file, cancellationToken);
                savedAttachments.Add(new StoredAttachment(
                    Id: attachmentId,
                    FileName: AttachmentRules.SafeFileName(file.FileName),
                    ContentType: string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
                    SizeBytes: stored.SizeBytes,
                    ChecksumSha256: stored.ChecksumSha256,
                    StoragePath: stored.StoragePath,
                    UploadedById: customerAccountId,
                    UploadedAt: now,
                    Visibility: AttachmentVisibilities.Customer));
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                var contract = await db.Set<Contract>()
                    .SingleOrDefaultAsync(
                        c => c.Id == documentId && c.CustomerId == customerId && c.IsAddendum == expectAddendum,
                        cancellationToken);

                if (contract is null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    DeleteFiles(savedAttachments);
                    return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.document_not_found",
                        ErrorMessage: "Hồ sơ không tồn tại hoặc không thuộc quyền truy cập của quý khách.");
                }

                var (isPendingConfirmation, isWaitingSign, _) =
                    await EvaluatePendingStateAsync(contract, customerAccountId, customerEmail, cancellationToken);

                if (!isPendingConfirmation && !isWaitingSign)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    DeleteFiles(savedAttachments);
                    return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.document_not_feedbackable",
                        ErrorMessage: "Hồ sơ không còn ở trạng thái chờ khách hàng xử lý để gửi phản hồi.");
                }

                if (contract.Version != input.ExpectedVersion || contract.ContentVersion != input.ContentVersion)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    DeleteFiles(savedAttachments);
                    return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.version_mismatch",
                        ErrorMessage: "Hồ sơ đã thay đổi phiên bản. Vui lòng tải lại trước khi gửi phản hồi.");
                }

                // Dùng chung khóa advisory với SubmitServiceRegistration để cấp mã YC-YYYY-NNNN duy nhất.
                await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(6006051)", cancellationToken);
                var prefix = $"YC-{now.Year}-";
                var sequence = await db.Set<CustomerRequest>()
                    .CountAsync(r => r.RequestCode.StartsWith(prefix), cancellationToken) + 1;
                var requestCode = $"{prefix}{sequence:D4}";

                var reasonText = string.IsNullOrWhiteSpace(targetSection)
                    ? feedbackType!
                    : $"{feedbackType} — {targetSection}";

                var request = new CustomerRequest
                {
                    Id = Guid.NewGuid(),
                    RequestCode = requestCode,
                    RequestType = DocumentFeedbackRequestType,
                    CustomerAccountId = customerAccountId,
                    CustomerId = customerId,
                    RelatedEntityType = normalizedDocType,
                    RelatedEntityId = contract.Id,
                    Reason = reasonText,
                    Content = content!,
                    Attachments = StoredAttachments.ToJson(savedAttachments),
                    Status = SubmittedStatus,
                    AssignedTo = contract.CreatedBy,
                    CreatedAt = now
                };
                db.Add(request);

                // Bảo vệ bất biến hồ sơ đã duyệt/ký (PB-55, ADR 0003):
                // - KHÔNG sửa nội dung (ContentVersion giữ nguyên) và KHÔNG đổi ContractStatus.
                // - Nếu đang ở bước chờ xác nhận trước khi ký, chỉ đổi trạng thái phối hợp sang FeedbackSubmitted
                //   để chặn xác nhận lại khi phản hồi chưa được xử lý.
                var confirmationStatusBefore = contract.CustomerConfirmationStatus.ToString();
                if (isPendingConfirmation)
                {
                    contract.CustomerConfirmationStatus = CustomerConfirmationStatus.FeedbackSubmitted;
                    contract.Version += 1;
                    contract.UpdatedAt = now;
                }

                var attachmentDtos = savedAttachments.Select(ToAttachmentDto).ToList();
                var response = new SubmitFeedbackResponse(
                    Id: request.Id,
                    RequestCode: request.RequestCode,
                    Status: request.Status,
                    DocumentType: normalizedDocType,
                    DocumentId: contract.Id,
                    DocumentCode: contract.Code,
                    FeedbackType: feedbackType!,
                    TargetSection: targetSection,
                    Content: content!,
                    CreatedAt: now,
                    Attachments: attachmentDtos);

                var responseJson = JsonSerializer.Serialize(response, CamelCaseJson);

                db.Add(new CustomerPortalIdempotencyKey
                {
                    Id = Guid.NewGuid(),
                    CustomerAccountId = customerAccountId,
                    IdempotencyKey = idempotencyKey!,
                    ActionType = FeedbackActionType,
                    RequestHash = requestHash,
                    StatusCode = StatusCodes.Status201Created,
                    ResponseJson = responseJson,
                    CreatedAt = now
                });

                var docLabel = expectAddendum ? "Phụ lục" : "Hợp đồng";

                db.Add(new Notification
                {
                    Id = Guid.NewGuid(),
                    RecipientUserId = contract.CreatedBy,
                    Title = $"Phản hồi mới {request.RequestCode} cho {docLabel} {contract.Code}",
                    Message = $"Khách hàng gửi phản hồi/đề nghị chỉnh sửa cho {docLabel} {contract.Code} (Mã tiếp nhận {request.RequestCode}).",
                    NotificationType = "DocumentFeedbackSubmitted",
                    RelatedEntityType = nameof(CustomerRequest),
                    RelatedEntityId = request.Id,
                    CreatedAt = now
                });

                db.Add(new OutboxEvent
                {
                    Id = Guid.NewGuid(),
                    EventType = "DocumentFeedbackSubmitted",
                    Payload = JsonSerializer.Serialize(new
                    {
                        requestId = request.Id,
                        requestCode = request.RequestCode,
                        documentType = normalizedDocType,
                        documentId = contract.Id,
                        documentCode = contract.Code,
                        customerId,
                        customerAccountId,
                        feedbackType,
                        targetSection,
                        recipientUserId = contract.CreatedBy,
                        createdAt = now
                    }, CamelCaseJson),
                    RelatedEntityType = nameof(CustomerRequest),
                    RelatedEntityId = request.Id,
                    Status = "Pending",
                    CreatedAt = now
                });

                db.Add(new SystemAuditLog
                {
                    Id = Guid.NewGuid(),
                    CustomerAccountId = customerAccountId,
                    Action = FeedbackActionType,
                    EntityType = nameof(CustomerRequest),
                    EntityId = request.Id,
                    EntityCode = request.RequestCode,
                    StatusAfter = SubmittedStatus,
                    Note = reasonText,
                    IpAddress = ipAddress,
                    ChangesJson = JsonSerializer.Serialize(new
                    {
                        after = new
                        {
                            requestCode = request.RequestCode,
                            documentType = normalizedDocType,
                            documentId = contract.Id,
                            documentCode = contract.Code,
                            feedbackType,
                            targetSection,
                            content,
                            attachmentCount = savedAttachments.Count
                        }
                    }, CamelCaseJson),
                    CreatedAt = now
                });

                if (isPendingConfirmation)
                {
                    db.Add(new SystemAuditLog
                    {
                        Id = Guid.NewGuid(),
                        CustomerAccountId = customerAccountId,
                        Action = "MarkContractFeedbackSubmitted",
                        EntityType = normalizedDocType,
                        EntityId = contract.Id,
                        EntityCode = contract.Code,
                        StatusBefore = confirmationStatusBefore,
                        StatusAfter = CustomerConfirmationStatus.FeedbackSubmitted.ToString(),
                        Note = $"Phản hồi {request.RequestCode}",
                        IpAddress = ipAddress,
                        CreatedAt = now
                    });
                }

                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return new(StatusCodes.Status201Created, Data: response);
            }
            catch (DbUpdateConcurrencyException)
            {
                await transaction.RollbackAsync(cancellationToken);
                DeleteFiles(savedAttachments);
                return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.concurrency_conflict",
                    ErrorMessage: "Hồ sơ vừa được cập nhật đồng thời. Vui lòng tải lại.");
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                await transaction.RollbackAsync(cancellationToken);
                DeleteFiles(savedAttachments);
                db.ChangeTracker.Clear();

                var racedKey = await FindIdempotencyKeyAsync(customerAccountId, idempotencyKey!, cancellationToken);
                if (racedKey is not null)
                {
                    return ResolveExistingIdempotency<SubmitFeedbackResponse>(racedKey, requestHash);
                }

                return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.concurrency_conflict",
                    ErrorMessage: "Yêu cầu đang được xử lý đồng thời. Vui lòng tải lại.");
            }
        }
        catch
        {
            DeleteFiles(savedAttachments);
            throw;
        }
    }

    public async Task<PortalFeedbackListDto> ListFeedbacksAsync(
        Guid customerId,
        string? documentTypeFilter,
        Guid? documentIdFilter,
        string? statusFilter,
        CancellationToken cancellationToken)
    {
        var query = db.Set<CustomerRequest>()
            .AsNoTracking()
            .Where(r => r.CustomerId == customerId && r.RequestType == DocumentFeedbackRequestType);

        var normalizedDocType = PortalDocumentTypes.Normalize(documentTypeFilter);
        if (!string.IsNullOrWhiteSpace(documentTypeFilter))
        {
            if (normalizedDocType is null)
            {
                return new PortalFeedbackListDto([], 0);
            }

            query = query.Where(r => r.RelatedEntityType == normalizedDocType);
        }

        if (documentIdFilter.HasValue)
        {
            query = query.Where(r => r.RelatedEntityId == documentIdFilter.Value);
        }

        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            var trimmedStatus = statusFilter.Trim();
            query = query.Where(r => r.Status == trimmedStatus);
        }

        var requests = await query
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

        if (requests.Count == 0)
        {
            return new PortalFeedbackListDto([], 0);
        }

        var contractIds = requests
            .Where(r => r.RelatedEntityId.HasValue
                && (r.RelatedEntityType == PortalDocumentTypes.Contract || r.RelatedEntityType == PortalDocumentTypes.Addendum))
            .Select(r => r.RelatedEntityId!.Value)
            .Distinct()
            .ToList();

        var contractLookup = contractIds.Count > 0
            ? await db.Set<Contract>()
                .AsNoTracking()
                .Where(c => contractIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => new { c.Code, c.Name }, cancellationToken)
            : [];

        var items = requests.Select(r =>
        {
            string? docCode = null;
            string? docTitle = null;
            if (r.RelatedEntityId.HasValue && contractLookup.TryGetValue(r.RelatedEntityId.Value, out var doc))
            {
                docCode = doc.Code;
                docTitle = doc.Name;
            }

            return ToFeedbackDto(r, docCode, docTitle);
        }).ToList();

        return new PortalFeedbackListDto(items, items.Count);
    }

    public async Task<PortalOperationResult<PortalAttachmentDownload>> OpenFeedbackAttachmentAsync(
        Guid customerId,
        Guid requestId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var request = await db.Set<CustomerRequest>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                r => r.Id == requestId
                    && r.CustomerId == customerId
                    && r.RequestType == DocumentFeedbackRequestType,
                cancellationToken);

        if (request is null)
        {
            return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tệp minh chứng không khả dụng.");
        }

        var attachment = StoredAttachments.FromJson(request.Attachments)
            .SingleOrDefault(a => a.Id == attachmentId);

        if (attachment is null)
        {
            return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tệp minh chứng không khả dụng.");
        }

        var stream = storage.OpenRead(attachment.StoragePath);
        if (stream is null)
        {
            return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tệp minh chứng không khả dụng.");
        }

        return new(StatusCodes.Status200OK, Data: new PortalAttachmentDownload(
            stream,
            string.IsNullOrWhiteSpace(attachment.ContentType) ? "application/octet-stream" : attachment.ContentType,
            attachment.FileName));
    }

    private async Task<(bool IsPendingConfirmation, bool IsWaitingCustomerSign, DateTimeOffset? SignExpiresAt)> EvaluatePendingStateAsync(
        Contract contract,
        Guid customerAccountId,
        string customerEmail,
        CancellationToken cancellationToken)
    {
        if (contract.Status is not (ContractStatus.Approved or ContractStatus.Active))
        {
            return (false, false, null);
        }

        var docType = contract.IsAddendum ? PortalDocumentTypes.Addendum : PortalDocumentTypes.Contract;

        var isAlreadySigned = await db.Set<EsignSession>()
            .AsNoTracking()
            .AnyAsync(
                s => s.DocumentId == contract.Id
                    && s.DocumentType == docType
                    && s.Status == "Signed",
                cancellationToken);

        if (isAlreadySigned)
        {
            return (false, false, null);
        }

        var isPendingConfirmation = contract.CustomerConfirmationStatus == CustomerConfirmationStatus.PendingConfirmation;

        var activeSessions = await db.Set<EsignSession>()
            .AsNoTracking()
            .Where(s => s.DocumentId == contract.Id
                && s.DocumentType == docType
                && (s.Status == "InProgress" || s.Status == "Signing"))
            .ToListAsync(cancellationToken);

        foreach (var session in activeSessions)
        {
            if (TryMatchCustomerSignRound(session.SignRounds, customerAccountId, customerEmail, out var expiresAt))
            {
                return (isPendingConfirmation, true, expiresAt);
            }
        }

        return (isPendingConfirmation, false, null);
    }

    private async Task<List<PortalFeedbackItemDto>> LoadFeedbackHistoryForDocumentAsync(
        Guid customerId,
        string documentType,
        Guid documentId,
        string documentCode,
        string documentTitle,
        CancellationToken cancellationToken)
    {
        var requests = await db.Set<CustomerRequest>()
            .AsNoTracking()
            .Where(r => r.CustomerId == customerId
                && r.RequestType == DocumentFeedbackRequestType
                && r.RelatedEntityType == documentType
                && r.RelatedEntityId == documentId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

        return requests.Select(r => ToFeedbackDto(r, documentCode, documentTitle)).ToList();
    }

    private async Task<CustomerPortalIdempotencyKey?> FindIdempotencyKeyAsync(
        Guid customerAccountId,
        string idempotencyKey,
        CancellationToken cancellationToken) =>
        await db.Set<CustomerPortalIdempotencyKey>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.CustomerAccountId == customerAccountId && x.IdempotencyKey == idempotencyKey,
                cancellationToken);

    private static PortalOperationResult<T> ResolveExistingIdempotency<T>(
        CustomerPortalIdempotencyKey existing,
        string requestHash)
    {
        if (!string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
        {
            return new(StatusCodes.Status409Conflict,
                ErrorCode: "customer_portal.idempotency_conflict",
                ErrorMessage: "Khóa chống gửi trùng đã được sử dụng cho một yêu cầu khác.");
        }

        return new(existing.StatusCode, RawJson: existing.ResponseJson);
    }

    private static bool TryMatchCustomerSignRound(
        string? signRoundsJson,
        Guid customerAccountId,
        string customerEmail,
        out DateTimeOffset? expiresAt)
    {
        expiresAt = null;
        if (string.IsNullOrWhiteSpace(signRoundsJson))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(signRoundsJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            // Sắp xếp theo thứ tự lượt ký (order / round) rồi giữ thứ tự mảng gốc;
            // theo ADR 0015 & UC-52, chỉ xét duy nhất Lượt ký đầu tiên chưa Signed (lượt hiện tại).
            var orderedRounds = new List<(int Order, int Index, JsonElement Element)>();
            var index = 0;
            foreach (var round in doc.RootElement.EnumerateArray())
            {
                if (round.ValueKind == JsonValueKind.Object)
                {
                    var order = TryGetInt(round, "order")
                        ?? TryGetInt(round, "Order")
                        ?? TryGetInt(round, "round")
                        ?? TryGetInt(round, "Round")
                        ?? int.MaxValue;
                    orderedRounds.Add((order, index, round));
                }

                index++;
            }

            orderedRounds.Sort((a, b) =>
            {
                var orderCompare = a.Order.CompareTo(b.Order);
                return orderCompare != 0 ? orderCompare : a.Index.CompareTo(b.Index);
            });

            foreach (var (_, _, round) in orderedRounds)
            {
                var status = TryGetString(round, "status") ?? TryGetString(round, "Status");
                if (string.Equals(status, "Signed", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Lượt đầu tiên chưa Signed chính là lượt hiện tại; không duyệt tiếp các lượt Pending đứng sau.
                if (status is not null
                    && !string.Equals(status, "Pending", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(status, "InProgress", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(status, "Waiting", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                // Nếu lượt ký khai báo party (Director | Customer theo ADR 0015), chỉ khớp khi là Customer
                // để tránh trùng email giữa người dùng nội bộ và tài khoản khách hàng (CONTEXT.md / ADR 0010).
                var party = TryGetString(round, "party") ?? TryGetString(round, "Party");
                if (!string.IsNullOrWhiteSpace(party)
                    && !string.Equals(party.Trim(), EsignSignerParties.Customer, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                var signerEmail = TryGetString(round, "signerEmail")
                    ?? TryGetString(round, "SignerEmail")
                    ?? TryGetString(round, "email")
                    ?? TryGetString(round, "Email");

                var signerAccountIdStr = TryGetString(round, "signerAccountId")
                    ?? TryGetString(round, "SignerAccountId")
                    ?? TryGetString(round, "customerAccountId")
                    ?? TryGetString(round, "CustomerAccountId");

                var matchesAccount = Guid.TryParse(signerAccountIdStr, out var parsedId) && parsedId == customerAccountId;
                var matchesEmail = !string.IsNullOrWhiteSpace(signerEmail)
                    && string.Equals(signerEmail.Trim(), customerEmail.Trim(), StringComparison.OrdinalIgnoreCase);

                if (matchesAccount || matchesEmail)
                {
                    var expiresStr = TryGetString(round, "expiresAt") ?? TryGetString(round, "ExpiresAt");
                    if (DateTimeOffset.TryParse(expiresStr, out var parsedExpires))
                    {
                        expiresAt = parsedExpires;
                    }

                    return true;
                }

                return false;
            }
        }
        catch (JsonException)
        {
            return false;
        }

        return false;
    }

    private static int? TryGetInt(JsonElement obj, string propertyName) =>
        obj.TryGetProperty(propertyName, out var prop)
            && prop.ValueKind == JsonValueKind.Number
            && prop.TryGetInt32(out var value)
            ? value
            : null;

    private static string? TryGetString(JsonElement obj, string propertyName) =>
        obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static void ValidateFeedbackFiles(IReadOnlyList<IFormFile> files, Dictionary<string, string[]> errors)
    {
        if (files.Count == 0) return;

        var fileErrors = new List<string>();
        if (files.Count > AttachmentRules.MaxFilesPerUpload)
        {
            fileErrors.Add($"Tối đa {AttachmentRules.MaxFilesPerUpload} tệp đính kèm cho mỗi lần phản hồi.");
        }

        foreach (var file in files)
        {
            var safeName = AttachmentRules.SafeFileName(file.FileName);
            var ext = Path.GetExtension(safeName).ToLowerInvariant();
            if (string.IsNullOrEmpty(ext) || !AttachmentRules.AllowedExtensions.Contains(ext))
            {
                fileErrors.Add($"Tệp '{safeName}' không đúng định dạng cho phép ({AttachmentRules.AllowedExtensionsText}).");
                continue;
            }

            if (file.Length <= 0 || file.Length > AttachmentRules.MaxFileSizeBytes)
            {
                fileErrors.Add($"Tệp '{safeName}' phải có dung lượng từ 1 byte đến 10 MB.");
            }
        }

        if (fileErrors.Count > 0)
        {
            errors["files"] = [.. fileErrors];
        }
    }

    private static async Task<string> ComputeFilesFingerprintAsync(
        IReadOnlyList<IFormFile> files,
        CancellationToken cancellationToken)
    {
        if (files.Count == 0) return "no-files";

        var parts = new List<string>(files.Count);
        foreach (var file in files)
        {
            await using var stream = file.OpenReadStream();
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
            parts.Add($"{AttachmentRules.SafeFileName(file.FileName)}:{file.Length}:{hash}");
        }

        return string.Join("|", parts);
    }

    private static string ComputeSha256(string input) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(input)));

    private void DeleteFiles(IEnumerable<StoredAttachment> attachments)
    {
        foreach (var attachment in attachments)
        {
            try
            {
                storage.Delete(attachment.StoragePath);
            }
            catch
            {
                // Bỏ qua lỗi dọn tệp để không che mất lỗi gốc.
            }
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException pg && pg.SqlState == PostgresErrorCodes.UniqueViolation;

    private static PortalPendingAttachmentDto ToAttachmentDto(StoredAttachment a) =>
        new(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt);

    private static PortalFeedbackItemDto ToFeedbackDto(CustomerRequest request, string? documentCode, string? documentTitle)
    {
        var rawReason = request.Reason ?? string.Empty;
        var feedbackType = rawReason.Split(" — ", 2, StringSplitOptions.None)[0];
        var attachments = StoredAttachments.FromJson(request.Attachments)
            .Select(ToAttachmentDto)
            .ToList();

        return new PortalFeedbackItemDto(
            Id: request.Id,
            RequestCode: request.RequestCode,
            DocumentType: request.RelatedEntityType ?? PortalDocumentTypes.Contract,
            DocumentId: request.RelatedEntityId,
            DocumentCode: documentCode,
            DocumentTitle: documentTitle,
            FeedbackType: feedbackType,
            Reason: request.Reason,
            Content: request.Content,
            Status: request.Status,
            CreatedAt: request.CreatedAt,
            Attachments: attachments);
    }
}
