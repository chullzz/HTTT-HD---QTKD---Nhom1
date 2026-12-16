using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.CustomerPortal;

public record PortalContractAddendumDto(
    Guid Id,
    string Code,
    string Name,
    Guid ParentContractId,
    string Status,
    DateTimeOffset? EffectiveDate,
    DateTimeOffset? ExpiryDate,
    decimal? ContractValue,
    string Currency,
    IReadOnlyList<string> ChangeTypes);

public record PortalContractSummaryDto(
    Guid Id,
    string Code,
    string Name,
    string Status,
    DateTimeOffset? EffectiveDate,
    DateTimeOffset? ExpiryDate,
    decimal? ContractValue,
    string Currency,
    bool IsAddendum,
    int AddendaCount,
    IReadOnlyList<PortalContractAddendumDto> Addenda);

public record PortalContractParentDto(
    Guid Id,
    string Code,
    string Name,
    string Status,
    DateTimeOffset? EffectiveDate,
    DateTimeOffset? ExpiryDate);

public record PortalContractChangeRequestItemDto(
    Guid Id,
    string RequestCode,
    Guid? ContractId,
    string? ContractCode,
    string? ContractName,
    string Content,
    string? Reason,
    string Status,
    DateTimeOffset CreatedAt);

public record PortalContractAttachmentDto(
    Guid Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset UploadedAt);

public record PortalContractDetailDto(
    Guid Id,
    string Code,
    string Name,
    bool IsAddendum,
    string Status,
    DateTimeOffset? EffectiveDate,
    DateTimeOffset? ExpiryDate,
    decimal? ContractValue,
    string Currency,
    string? PaymentTerms,
    string? ServiceTerms,
    IReadOnlyList<string> ChangeTypes,
    string? OwnerName,
    bool CanRequestChange,
    PortalContractParentDto? ParentContract,
    IReadOnlyList<PortalContractAddendumDto> Addenda,
    IReadOnlyList<PortalContractAttachmentDto> Attachments,
    IReadOnlyList<PortalContractChangeRequestItemDto> ChangeRequests);

public record SubmitContractChangeInput(string? ChangeType, string? Content, string? Reason);

public record SubmitContractChangeResponse(
    Guid Id,
    string RequestCode,
    string Status,
    Guid ContractId,
    string ContractCode,
    string? ChangeType,
    string Content,
    string Reason,
    DateTimeOffset CreatedAt);

/// <summary>
/// Cổng khách hàng: tra cứu Hợp đồng &amp; Phụ lục của mình (UC-55, PB-56)
/// và gửi đề nghị thay đổi hợp đồng để Kinh doanh lập Phụ lục (UC-56, PB-57).
/// </summary>
public sealed class CustomerPortalContractsService(
    AppDbContext db,
    IAttachmentStorage storage,
    TimeProvider clock)
{
    public const string ContractChangeRequestType = "ContractChange";
    public const string ContractRelatedEntityType = "Contract";
    private const string ChangeRequestActionType = "SubmitContractChangeRequest";
    private const string SubmittedStatus = "Submitted";
    private const int MaxContentLength = 2000;
    private const int MaxReasonLength = 1000;

    private static readonly JsonSerializerOptions CamelCaseJson = new(JsonSerializerDefaults.Web);

    private static readonly ContractStatus[] VisibleStatuses =
    [
        ContractStatus.Approved,
        ContractStatus.Active,
        ContractStatus.Expired
    ];

    private static readonly IReadOnlyDictionary<string, string> ChangeTypeLabels =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["ExtendTerm"] = "Gia hạn thời hạn hợp đồng",
            ["AdjustValue"] = "Điều chỉnh giá trị / phạm vi tài chính",
            ["ChangeServiceScope"] = "Bổ sung / điều chỉnh dịch vụ",
            ["ChangePaymentTerms"] = "Thay đổi điều khoản thanh toán",
            ["Other"] = "Thay đổi khác"
        };

    public async Task<IReadOnlyList<PortalContractSummaryDto>> ListAsync(
        Guid customerId,
        string? q,
        string? status,
        CancellationToken cancellationToken)
    {
        ContractStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<ContractStatus>(status.Trim(), ignoreCase: true, out var parsed)
                || !VisibleStatuses.Contains(parsed))
            {
                return [];
            }

            statusFilter = parsed;
        }

        var search = string.IsNullOrWhiteSpace(q) ? null : q.Trim();

        var allVisible = await db.Set<Contract>()
            .AsNoTracking()
            .Where(c => c.CustomerId == customerId && VisibleStatuses.Contains(c.Status))
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new ContractListRow(
                c.Id,
                c.Code,
                c.Name,
                c.IsAddendum,
                c.ParentContractId,
                c.Status,
                c.EffectiveDate,
                c.ExpiryDate,
                c.ContractValue,
                c.Currency,
                c.ChangeTypes))
            .ToListAsync(cancellationToken);

        var addendaByParent = allVisible
            .Where(c => c.IsAddendum && c.ParentContractId.HasValue)
            .GroupBy(c => c.ParentContractId!.Value)
            .ToDictionary(
                g => g.Key,
                g => g.Select(ToAddendumDto).ToList());

        var result = new List<PortalContractSummaryDto>();
        foreach (var parent in allVisible.Where(c => !c.IsAddendum))
        {
            var addenda = addendaByParent.GetValueOrDefault(parent.Id, []);
            var parentMatches = MatchesFilter(parent.Code, parent.Name, parent.Status, search, statusFilter);
            var matchingAddenda = addenda
                .Where(a => MatchesFilter(a.Code, a.Name, Enum.Parse<ContractStatus>(a.Status), search, statusFilter))
                .ToList();

            if (!parentMatches && matchingAddenda.Count == 0)
                continue;

            var displayedAddenda = (search is null && statusFilter is null) || parentMatches
                ? addenda
                : matchingAddenda;

            result.Add(new PortalContractSummaryDto(
                Id: parent.Id,
                Code: parent.Code,
                Name: parent.Name,
                Status: parent.Status.ToString(),
                EffectiveDate: parent.EffectiveDate,
                ExpiryDate: parent.ExpiryDate,
                ContractValue: parent.ContractValue,
                Currency: parent.Currency,
                IsAddendum: false,
                AddendaCount: displayedAddenda.Count,
                Addenda: displayedAddenda));
        }

        return result;
    }

    public async Task<PortalOperationResult<PortalContractDetailDto>> GetDetailAsync(
        Guid customerId,
        Guid contractId,
        CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                c => c.Id == contractId && c.CustomerId == customerId && VisibleStatuses.Contains(c.Status),
                cancellationToken);

        if (contract is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.contract_not_found",
                ErrorMessage: "Hợp đồng hoặc phụ lục không khả dụng hoặc bạn không có quyền truy cập.");
        }

        PortalContractParentDto? parentContract = null;
        IReadOnlyList<PortalContractAddendumDto> addenda = [];

        if (contract.IsAddendum && contract.ParentContractId is { } parentId)
        {
            var parent = await db.Set<Contract>()
                .AsNoTracking()
                .Where(c => c.Id == parentId && c.CustomerId == customerId)
                .Select(c => new PortalContractParentDto(
                    c.Id,
                    c.Code,
                    c.Name,
                    c.Status.ToString(),
                    c.EffectiveDate,
                    c.ExpiryDate))
                .SingleOrDefaultAsync(cancellationToken);

            parentContract = parent;
        }
        else if (!contract.IsAddendum)
        {
            var childRows = await db.Set<Contract>()
                .AsNoTracking()
                .Where(c => c.ParentContractId == contract.Id
                    && c.CustomerId == customerId
                    && c.IsAddendum
                    && VisibleStatuses.Contains(c.Status))
                .OrderByDescending(c => c.CreatedAt)
                .Select(c => new ContractListRow(
                    c.Id,
                    c.Code,
                    c.Name,
                    c.IsAddendum,
                    c.ParentContractId,
                    c.Status,
                    c.EffectiveDate,
                    c.ExpiryDate,
                    c.ContractValue,
                    c.Currency,
                    c.ChangeTypes))
                .ToListAsync(cancellationToken);

            addenda = childRows.Select(ToAddendumDto).ToList();
        }

        var ownerName = await db.Set<User>()
            .AsNoTracking()
            .Where(u => u.Id == contract.CreatedBy)
            .Select(u => u.FullName)
            .SingleOrDefaultAsync(cancellationToken);

        var visibleAttachments = StoredAttachments.FromJson(contract.Attachments)
            .Where(AttachmentVisibilities.IsCustomerVisible)
            .Select(a => new PortalContractAttachmentDto(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt))
            .ToList();

        var changeRequests = contract.IsAddendum
            ? []
            : await db.Set<CustomerRequest>()
                .AsNoTracking()
                .Where(r => r.CustomerId == customerId
                    && r.RequestType == ContractChangeRequestType
                    && r.RelatedEntityType == ContractRelatedEntityType
                    && r.RelatedEntityId == contract.Id)
                .OrderByDescending(r => r.CreatedAt)
                .Select(r => new PortalContractChangeRequestItemDto(
                    r.Id,
                    r.RequestCode,
                    r.RelatedEntityId,
                    contract.Code,
                    contract.Name,
                    r.Content,
                    r.Reason,
                    r.Status,
                    r.CreatedAt))
                .ToListAsync(cancellationToken);

        var canRequestChange = !contract.IsAddendum
            && (contract.Status == ContractStatus.Approved || contract.Status == ContractStatus.Active);

        return new(StatusCodes.Status200OK, Data: new PortalContractDetailDto(
            Id: contract.Id,
            Code: contract.Code,
            Name: contract.Name,
            IsAddendum: contract.IsAddendum,
            Status: contract.Status.ToString(),
            EffectiveDate: contract.EffectiveDate,
            ExpiryDate: contract.ExpiryDate,
            ContractValue: contract.ContractValue,
            Currency: contract.Currency,
            PaymentTerms: contract.PaymentTerms,
            ServiceTerms: contract.ServiceTerms,
            ChangeTypes: ParseChangeTypes(contract.ChangeTypes),
            OwnerName: ownerName,
            CanRequestChange: canRequestChange,
            ParentContract: parentContract,
            Addenda: addenda,
            Attachments: visibleAttachments,
            ChangeRequests: changeRequests));
    }

    public async Task<PortalOperationResult<PortalAttachmentDownload>> OpenAttachmentAsync(
        Guid customerId,
        Guid contractId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var contract = await db.Set<Contract>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                c => c.Id == contractId && c.CustomerId == customerId && VisibleStatuses.Contains(c.Status),
                cancellationToken);

        if (contract is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tài liệu không còn khả dụng hoặc bạn không có quyền truy cập.");
        }

        var attachment = StoredAttachments.FromJson(contract.Attachments)
            .SingleOrDefault(a => a.Id == attachmentId && AttachmentVisibilities.IsCustomerVisible(a));

        if (attachment is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tài liệu không còn khả dụng hoặc bạn không có quyền truy cập.");
        }

        var stream = storage.OpenRead(attachment.StoragePath);
        if (stream is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tài liệu không còn khả dụng.");
        }

        return new(StatusCodes.Status200OK, Data: new PortalAttachmentDownload(
            stream,
            string.IsNullOrWhiteSpace(attachment.ContentType) ? "application/octet-stream" : attachment.ContentType,
            attachment.FileName));
    }

    public async Task<PortalOperationResult<SubmitContractChangeResponse>> SubmitChangeRequestAsync(
        Guid customerId,
        Guid customerAccountId,
        string? ipAddress,
        Guid contractId,
        string? idempotencyKeyRaw,
        SubmitContractChangeInput input,
        CancellationToken cancellationToken)
    {
        var normalizedKey = string.IsNullOrWhiteSpace(idempotencyKeyRaw) ? null : idempotencyKeyRaw.Trim();
        if (normalizedKey is not null && normalizedKey.Length > 128)
        {
            return new(StatusCodes.Status400BadRequest,
                ErrorCode: "customer_portal.validation_failed",
                ErrorMessage: "Idempotency-Key không hợp lệ (tối đa 128 ký tự).");
        }

        var errors = ValidateChangeInput(input, out var changeType, out var content, out var reason);
        if (errors.Count > 0)
        {
            return new(StatusCodes.Status400BadRequest,
                ErrorCode: "customer_portal.validation_failed",
                ErrorMessage: "Thông tin đề nghị thay đổi hợp đồng chưa đầy đủ hoặc không hợp lệ.",
                Errors: errors);
        }

        var requestHash = normalizedKey is null
            ? null
            : ComputeHash($"{contractId:N}|{changeType}|{content}|{reason}");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var contract = await db.Set<Contract>()
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == contractId && c.CustomerId == customerId, cancellationToken);

        if (contract is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.contract_not_found",
                ErrorMessage: "Hợp đồng không tồn tại hoặc không thuộc quyền truy cập của quý khách.");
        }

        if (contract.IsAddendum
            || (contract.Status != ContractStatus.Approved && contract.Status != ContractStatus.Active))
        {
            await transaction.RollbackAsync(cancellationToken);
            return new(StatusCodes.Status409Conflict,
                ErrorCode: "customer_portal.contract_change_not_allowed",
                ErrorMessage: "Chỉ được gửi đề nghị thay đổi cho Hợp đồng đang ở trạng thái Đã duyệt hoặc Hiệu lực.");
        }

        var now = clock.GetUtcNow();

        // Dùng chung khóa advisory với SubmitServiceRegistration và SubmitFeedback để tuần tự hóa kiểm tra Idempotency-Key và cấp mã YC-YYYY-NNNN duy nhất.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(6006051)", cancellationToken);
        if (normalizedKey is not null)
        {
            var existingKey = await db.Set<CustomerPortalIdempotencyKey>()
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    k => k.CustomerAccountId == customerAccountId
                        && k.ActionType == ChangeRequestActionType
                        && k.IdempotencyKey == normalizedKey,
                    cancellationToken);

            if (existingKey is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
                if (!string.Equals(existingKey.RequestHash, requestHash, StringComparison.Ordinal))
                {
                    return new(StatusCodes.Status409Conflict,
                        ErrorCode: "customer_portal.idempotency_conflict",
                        ErrorMessage: "Idempotency-Key đã được sử dụng cho một nội dung đề nghị khác.");
                }

                var replayed = JsonSerializer.Deserialize<SubmitContractChangeResponse>(existingKey.ResponseJson, CamelCaseJson)!;
                return new(existingKey.StatusCode, Data: replayed);
            }
        }

        var prefix = $"YC-{now.Year}-";
        var sequence = await db.Set<CustomerRequest>()
            .CountAsync(r => r.RequestCode.StartsWith(prefix), cancellationToken) + 1;
        var requestCode = $"{prefix}{sequence:D4}";

        var storedContent = changeType is null
            ? content!
            : $"[{ChangeTypeLabels.GetValueOrDefault(changeType, changeType)}] {content}";

        var request = new CustomerRequest
        {
            Id = Guid.NewGuid(),
            RequestCode = requestCode,
            RequestType = ContractChangeRequestType,
            CustomerAccountId = customerAccountId,
            CustomerId = customerId,
            RelatedEntityType = ContractRelatedEntityType,
            RelatedEntityId = contract.Id,
            Content = storedContent,
            Reason = reason!,
            Status = SubmittedStatus,
            AssignedTo = contract.CreatedBy,
            CreatedAt = now
        };
        db.Add(request);

        var response = new SubmitContractChangeResponse(
            Id: request.Id,
            RequestCode: request.RequestCode,
            Status: request.Status,
            ContractId: contract.Id,
            ContractCode: contract.Code,
            ChangeType: changeType,
            Content: storedContent,
            Reason: reason!,
            CreatedAt: now);

        if (normalizedKey is not null)
        {
            db.Add(new CustomerPortalIdempotencyKey
            {
                Id = Guid.NewGuid(),
                CustomerAccountId = customerAccountId,
                IdempotencyKey = normalizedKey,
                ActionType = ChangeRequestActionType,
                RequestHash = requestHash!,
                StatusCode = StatusCodes.Status201Created,
                ResponseJson = JsonSerializer.Serialize(response, CamelCaseJson),
                CreatedAt = now
            });
        }

        db.Add(new Notification
        {
            Id = Guid.NewGuid(),
            RecipientUserId = contract.CreatedBy,
            Title = $"Đề nghị thay đổi hợp đồng {request.RequestCode} cho {contract.Code}",
            Message = $"Khách hàng đề nghị lập phụ lục cho Hợp đồng {contract.Code} (Mã yêu cầu {request.RequestCode}).",
            NotificationType = "ContractChangeRequested",
            RelatedEntityType = nameof(CustomerRequest),
            RelatedEntityId = request.Id,
            CreatedAt = now
        });

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            CustomerAccountId = customerAccountId,
            Action = ChangeRequestActionType,
            EntityType = nameof(CustomerRequest),
            EntityId = request.Id,
            EntityCode = request.RequestCode,
            StatusAfter = SubmittedStatus,
            Note = reason,
            IpAddress = ipAddress,
            ChangesJson = JsonSerializer.Serialize(new
            {
                after = new
                {
                    requestCode = request.RequestCode,
                    contractId = contract.Id,
                    contractCode = contract.Code,
                    changeType,
                    content = storedContent,
                    reason
                }
            }, CamelCaseJson),
            CreatedAt = now
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new(StatusCodes.Status201Created, Data: response);
    }

    public async Task<IReadOnlyList<PortalContractChangeRequestItemDto>> ListChangeRequestsAsync(
        Guid customerId,
        Guid? contractId,
        CancellationToken cancellationToken)
    {
        var query = db.Set<CustomerRequest>()
            .AsNoTracking()
            .Where(r => r.CustomerId == customerId && r.RequestType == ContractChangeRequestType);

        if (contractId.HasValue)
        {
            query = query.Where(r => r.RelatedEntityId == contractId.Value);
        }

        var rows = await query
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

        var contractIds = rows
            .Where(r => r.RelatedEntityId.HasValue)
            .Select(r => r.RelatedEntityId!.Value)
            .Distinct()
            .ToList();

        var contractsById = contractIds.Count == 0
            ? new Dictionary<Guid, (string Code, string Name)>()
            : await db.Set<Contract>()
                .AsNoTracking()
                .Where(c => contractIds.Contains(c.Id) && c.CustomerId == customerId)
                .Select(c => new { c.Id, c.Code, c.Name })
                .ToDictionaryAsync(c => c.Id, c => (c.Code, c.Name), cancellationToken);

        return rows.Select(r =>
        {
            (string Code, string Name)? info = r.RelatedEntityId is { } id && contractsById.TryGetValue(id, out var found)
                ? found
                : null;
            return new PortalContractChangeRequestItemDto(
                Id: r.Id,
                RequestCode: r.RequestCode,
                ContractId: r.RelatedEntityId,
                ContractCode: info?.Code,
                ContractName: info?.Name,
                Content: r.Content,
                Reason: r.Reason,
                Status: r.Status,
                CreatedAt: r.CreatedAt);
        }).ToList();
    }

    private static Dictionary<string, string[]> ValidateChangeInput(
        SubmitContractChangeInput input,
        out string? changeType,
        out string? content,
        out string? reason)
    {
        var errors = new Dictionary<string, string[]>();

        changeType = string.IsNullOrWhiteSpace(input.ChangeType) ? null : input.ChangeType.Trim();
        if (changeType is not null && !ChangeTypeLabels.ContainsKey(changeType))
        {
            errors["changeType"] = ["Loại nội dung đề nghị thay đổi không hợp lệ."];
        }

        content = string.IsNullOrWhiteSpace(input.Content) ? null : input.Content.Trim();
        if (content is null)
        {
            errors["content"] = ["Vui lòng nhập nội dung đề nghị thay đổi."];
        }
        else if (content.Length > MaxContentLength)
        {
            errors["content"] = [$"Nội dung đề nghị tối đa {MaxContentLength} ký tự."];
        }

        reason = string.IsNullOrWhiteSpace(input.Reason) ? null : input.Reason.Trim();
        if (reason is null)
        {
            errors["reason"] = ["Vui lòng nhập lý do đề nghị thay đổi."];
        }
        else if (reason.Length > MaxReasonLength)
        {
            errors["reason"] = [$"Lý do đề nghị tối đa {MaxReasonLength} ký tự."];
        }

        return errors;
    }

    private static bool MatchesFilter(
        string code,
        string name,
        ContractStatus status,
        string? search,
        ContractStatus? statusFilter)
    {
        if (statusFilter.HasValue && status != statusFilter.Value)
            return false;

        if (search is not null
            && !code.Contains(search, StringComparison.OrdinalIgnoreCase)
            && !name.Contains(search, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    private static PortalContractAddendumDto ToAddendumDto(ContractListRow row) => new(
        Id: row.Id,
        Code: row.Code,
        Name: row.Name,
        ParentContractId: row.ParentContractId ?? Guid.Empty,
        Status: row.Status.ToString(),
        EffectiveDate: row.EffectiveDate,
        ExpiryDate: row.ExpiryDate,
        ContractValue: row.ContractValue,
        Currency: row.Currency,
        ChangeTypes: ParseChangeTypes(row.ChangeTypes));

    private static IReadOnlyList<string> ParseChangeTypes(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return [];

        try
        {
            return JsonSerializer.Deserialize<List<string>>(raw) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string ComputeHash(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexStringLower(bytes);
    }

    private sealed record ContractListRow(
        Guid Id,
        string Code,
        string Name,
        bool IsAddendum,
        Guid? ParentContractId,
        ContractStatus Status,
        DateTimeOffset? EffectiveDate,
        DateTimeOffset? ExpiryDate,
        decimal? ContractValue,
        string Currency,
        string? ChangeTypes);
}
