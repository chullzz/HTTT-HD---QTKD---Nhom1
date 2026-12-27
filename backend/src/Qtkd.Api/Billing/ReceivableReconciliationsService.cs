using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Billing;

public sealed record ReceivableReconciliationAttachmentDto(
    Guid Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset UploadedAt);

public sealed record ReceivableReconciliationExchangeDto(
    Guid Id,
    string AuthorType,
    Guid AuthorId,
    string AuthorName,
    string Message,
    IReadOnlyList<ReceivableReconciliationAttachmentDto> Attachments,
    DateTimeOffset CreatedAt);

public sealed record ReceivableReconciliationSummaryDto(
    Guid Id,
    string RequestCode,
    Guid? CustomerId,
    string CustomerCode,
    string CustomerName,
    Guid ReceivableId,
    Guid PaymentSheetId,
    string PaymentSheetCode,
    string? PaymentRecordReference,
    string Content,
    string Status,
    Guid? AssignedTo,
    string? AssignedToName,
    string? ResolutionResult,
    DateTimeOffset? ResolvedAt,
    int AttachmentCount,
    int ExchangeCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record ReceivableReconciliationDetailDto(
    Guid Id,
    string RequestCode,
    Guid? CustomerId,
    string CustomerCode,
    string CustomerName,
    string? ContactName,
    string? ContactEmail,
    Guid ReceivableId,
    Guid PaymentSheetId,
    string PaymentSheetCode,
    string ContractCode,
    string PeriodName,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    DateTimeOffset DueDate,
    string ReceivableStatus,
    string? PaymentRecordReference,
    string Content,
    string Status,
    Guid? AssignedTo,
    string? AssignedToName,
    string? ResolutionResult,
    Guid? ResolvedBy,
    string? ResolvedByName,
    DateTimeOffset? ResolvedAt,
    IReadOnlyList<ReceivableReconciliationAttachmentDto> Attachments,
    IReadOnlyList<ReceivableReconciliationExchangeDto> Exchanges,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record ReceivableReconciliationListResponse(
    IReadOnlyList<ReceivableReconciliationSummaryDto> Items,
    int TotalCount);

public sealed record RespondReceivableReconciliationInput(
    string? Status,
    string? Message,
    string? ResolutionResult,
    IReadOnlyList<IFormFile>? Files);

public sealed record ReceivableReconciliationOperationResult<T>(
    int StatusCode,
    T? Data = default,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    Dictionary<string, string[]>? Errors = null);

public sealed record ReceivableReconciliationFileDownload(
    Stream Stream,
    string ContentType,
    string FileName);

/// <summary>
/// Phía nội bộ Kế toán xử lý Đề nghị đối chiếu công nợ / bổ sung chứng từ của Khách hàng (PB-64, UC-63, TASK-97).
/// Lưu nội dung trao đổi, kết quả xử lý và trạng thái; không tự thay đổi số đã thu của Công nợ hay Bảng thanh toán.
/// </summary>
public sealed class ReceivableReconciliationsService(
    AppDbContext db,
    IAttachmentStorage storage,
    TimeProvider clock)
{
    private static readonly JsonSerializerOptions CamelCaseJson = new(JsonSerializerDefaults.Web);

    private static readonly string[] AccountantTransitionStatuses =
    [
        ReceivableReconciliationConstants.StatusInProgress,
        ReceivableReconciliationConstants.StatusResolved,
        ReceivableReconciliationConstants.StatusClosed,
    ];

    public async Task<ReceivableReconciliationOperationResult<ReceivableReconciliationListResponse>> ListAsync(
        string? statusRaw,
        Guid? customerId,
        string? requestCode,
        CancellationToken cancellationToken)
    {
        string? normalizedStatus = null;
        if (!string.IsNullOrWhiteSpace(statusRaw))
        {
            normalizedStatus = ReceivableReconciliationConstants.NormalizeStatus(statusRaw);
            if (normalizedStatus is null)
            {
                return new(StatusCodes.Status400BadRequest,
                    ErrorCode: "receivable_reconciliation.invalid_status",
                    ErrorMessage: "Trạng thái đề nghị đối chiếu không hợp lệ.",
                    Errors: new Dictionary<string, string[]> { ["status"] = ["Trạng thái đề nghị đối chiếu không hợp lệ."] });
            }
        }

        var query = db.Set<CustomerRequest>()
            .AsNoTracking()
            .Where(r => r.RequestType == ReceivableReconciliationConstants.RequestType
                && r.RelatedEntityType == ReceivableReconciliationConstants.RelatedEntityType
                && r.RelatedEntityId.HasValue);

        if (normalizedStatus is not null)
        {
            query = query.Where(r => r.Status == normalizedStatus);
        }

        if (customerId.HasValue)
        {
            query = query.Where(r => r.CustomerId == customerId.Value);
        }

        if (!string.IsNullOrWhiteSpace(requestCode))
        {
            var term = requestCode.Trim();
            query = query.Where(r => EF.Functions.ILike(r.RequestCode, $"%{term}%"));
        }

        var rows = await query
            .OrderBy(r => r.Status == ReceivableReconciliationConstants.StatusSubmitted ? 0
                : r.Status == ReceivableReconciliationConstants.StatusInProgress ? 1 : 2)
            .ThenByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return new(StatusCodes.Status200OK, Data: new ReceivableReconciliationListResponse([], 0));
        }

        var receivableIds = rows.Select(r => r.RelatedEntityId!.Value).Distinct().ToList();
        var receivableMeta = await (
            from r in db.Set<Receivable>().AsNoTracking()
            join ps in db.Set<PaymentSheet>().AsNoTracking() on r.PaymentSheetId equals ps.Id
            join c in db.Set<Customer>().AsNoTracking() on r.CustomerId equals c.Id
            where receivableIds.Contains(r.Id)
            select new
            {
                r.Id,
                r.PaymentSheetId,
                PaymentSheetCode = ps.Code,
                CustomerCode = c.Code,
                CustomerName = c.Name,
            }).ToDictionaryAsync(x => x.Id, cancellationToken);

        var assignedIds = rows.Where(r => r.AssignedTo.HasValue).Select(r => r.AssignedTo!.Value).Distinct().ToList();
        var userNames = assignedIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Set<User>().AsNoTracking()
                .Where(u => assignedIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);

        var items = new List<ReceivableReconciliationSummaryDto>(rows.Count);
        foreach (var row in rows)
        {
            if (!receivableMeta.TryGetValue(row.RelatedEntityId!.Value, out var meta)) continue;

            items.Add(new ReceivableReconciliationSummaryDto(
                Id: row.Id,
                RequestCode: row.RequestCode,
                CustomerId: row.CustomerId,
                CustomerCode: meta.CustomerCode,
                CustomerName: meta.CustomerName,
                ReceivableId: meta.Id,
                PaymentSheetId: meta.PaymentSheetId,
                PaymentSheetCode: meta.PaymentSheetCode,
                PaymentRecordReference: row.PaymentRecordReference,
                Content: row.Content,
                Status: row.Status,
                AssignedTo: row.AssignedTo,
                AssignedToName: row.AssignedTo.HasValue ? userNames.GetValueOrDefault(row.AssignedTo.Value) : null,
                ResolutionResult: row.ResolutionResult,
                ResolvedAt: row.ResolvedAt,
                AttachmentCount: StoredAttachments.FromJson(row.Attachments).Count,
                ExchangeCount: CustomerRequestExchanges.FromJson(row.Exchanges).Count,
                CreatedAt: row.CreatedAt,
                UpdatedAt: row.UpdatedAt));
        }

        return new(StatusCodes.Status200OK, Data: new ReceivableReconciliationListResponse(items, items.Count));
    }

    public async Task<ReceivableReconciliationOperationResult<ReceivableReconciliationDetailDto>> GetDetailAsync(
        Guid requestId,
        CancellationToken cancellationToken)
    {
        var detail = await LoadDetailAsync(requestId, cancellationToken);
        if (detail is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "receivable_reconciliation.not_found",
                ErrorMessage: "Không tìm thấy đề nghị đối chiếu công nợ.");
        }

        return new(StatusCodes.Status200OK, Data: detail);
    }

    public async Task<ReceivableReconciliationOperationResult<ReceivableReconciliationDetailDto>> RespondAsync(
        Guid requestId,
        Guid actorUserId,
        string? ipAddress,
        RespondReceivableReconciliationInput input,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        string? nextStatus = null;
        if (!string.IsNullOrWhiteSpace(input.Status))
        {
            nextStatus = AccountantTransitionStatuses.FirstOrDefault(
                s => string.Equals(s, input.Status.Trim(), StringComparison.OrdinalIgnoreCase));
            if (nextStatus is null)
            {
                errors["status"] = ["Trạng thái cập nhật chỉ chấp nhận Đang xử lý (InProgress), Đã xử lý (Resolved) hoặc Đã đóng (Closed)."];
            }
        }

        var message = string.IsNullOrWhiteSpace(input.Message) ? null : input.Message.Trim();
        if (message is not null && message.Length > ReceivableReconciliationConstants.MaxExchangeMessageLength)
        {
            errors["message"] = [$"Nội dung trao đổi tối đa {ReceivableReconciliationConstants.MaxExchangeMessageLength} ký tự."];
        }

        var resolution = string.IsNullOrWhiteSpace(input.ResolutionResult) ? null : input.ResolutionResult.Trim();
        if (resolution is not null && resolution.Length > ReceivableReconciliationConstants.MaxResolutionLength)
        {
            errors["resolutionResult"] = [$"Kết quả xử lý tối đa {ReceivableReconciliationConstants.MaxResolutionLength} ký tự."];
        }

        var files = input.Files ?? [];
        ReceivableAttachmentValidator.ValidateFiles(files, errors);

        if (nextStatus is null && message is null && resolution is null && files.Count == 0)
        {
            errors["message"] = ["Vui lòng nhập nội dung trao đổi, kết quả xử lý hoặc chọn trạng thái mới."];
        }

        if (errors.Count > 0)
        {
            return new(StatusCodes.Status400BadRequest,
                ErrorCode: "receivable_reconciliation.validation_failed",
                ErrorMessage: "Thông tin xử lý đề nghị đối chiếu không hợp lệ.",
                Errors: errors);
        }

        var savedAttachments = new List<StoredAttachment>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var request = await db.Set<CustomerRequest>()
                .SingleOrDefaultAsync(
                    r => r.Id == requestId && r.RequestType == ReceivableReconciliationConstants.RequestType,
                    cancellationToken);

            if (request is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status404NotFound,
                    ErrorCode: "receivable_reconciliation.not_found",
                    ErrorMessage: "Không tìm thấy đề nghị đối chiếu công nợ.");
            }

            if (string.Equals(request.Status, ReceivableReconciliationConstants.StatusClosed, StringComparison.OrdinalIgnoreCase))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status409Conflict,
                    ErrorCode: "receivable_reconciliation.already_closed",
                    ErrorMessage: "Đề nghị đối chiếu đã đóng và không thể cập nhật thêm.");
            }

            var effectiveResolution = resolution ?? request.ResolutionResult;
            if (nextStatus is not null
                && ReceivableReconciliationConstants.IsFinalStatus(nextStatus)
                && string.IsNullOrWhiteSpace(effectiveResolution))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status400BadRequest,
                    ErrorCode: "receivable_reconciliation.validation_failed",
                    ErrorMessage: "Vui lòng ghi kết quả xử lý trước khi hoàn tất đề nghị đối chiếu.",
                    Errors: new Dictionary<string, string[]>
                    {
                        ["resolutionResult"] = ["Vui lòng ghi kết quả xử lý trước khi chuyển sang Đã xử lý hoặc Đã đóng."],
                    });
            }

            var actorName = await db.Set<User>()
                .AsNoTracking()
                .Where(u => u.Id == actorUserId)
                .Select(u => u.FullName)
                .SingleOrDefaultAsync(cancellationToken) ?? "Nhân viên Kế toán";

            var now = clock.GetUtcNow();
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
                    UploadedById: actorUserId,
                    UploadedAt: now,
                    Visibility: AttachmentVisibilities.Customer));
            }

            var statusBefore = request.Status;
            if (nextStatus is not null)
            {
                request.Status = nextStatus;
            }
            else if (string.Equals(request.Status, ReceivableReconciliationConstants.StatusSubmitted, StringComparison.OrdinalIgnoreCase))
            {
                request.Status = ReceivableReconciliationConstants.StatusInProgress;
            }

            request.AssignedTo ??= actorUserId;

            if (resolution is not null)
            {
                request.ResolutionResult = resolution;
            }

            if (ReceivableReconciliationConstants.IsFinalStatus(request.Status))
            {
                request.ResolvedBy = actorUserId;
                request.ResolvedAt ??= now;
            }

            var exchanges = CustomerRequestExchanges.FromJson(request.Exchanges);
            if (message is not null || savedAttachments.Count > 0)
            {
                exchanges.Add(new CustomerRequestExchangeItem(
                    Id: Guid.NewGuid(),
                    AuthorType: ReceivableReconciliationConstants.AuthorAccountant,
                    AuthorId: actorUserId,
                    AuthorName: actorName,
                    Message: message ?? "Đính kèm tài liệu đối chiếu.",
                    Attachments: savedAttachments,
                    CreatedAt: now,
                    Visibility: AttachmentVisibilities.Customer));
                request.Exchanges = CustomerRequestExchanges.ToJson(exchanges);
            }

            request.UpdatedAt = now;

            if (request.CustomerAccountId is { } recipientCustomerAccountId)
            {
                var notifTitle = ReceivableReconciliationConstants.IsFinalStatus(request.Status)
                    ? $"Đề nghị đối chiếu {request.RequestCode} đã có kết quả xử lý"
                    : $"Phòng Kế toán đã phản hồi đề nghị đối chiếu {request.RequestCode}";
                var notifBody = !string.IsNullOrWhiteSpace(request.ResolutionResult)
                    ? request.ResolutionResult
                    : message ?? $"Trạng thái đề nghị {request.RequestCode} đã được cập nhật.";

                db.Add(new Notification
                {
                    Id = Guid.NewGuid(),
                    RecipientCustomerAccountId = recipientCustomerAccountId,
                    Title = notifTitle,
                    Message = notifBody,
                    NotificationType = "ReceivableReconciliationUpdated",
                    RelatedEntityType = nameof(CustomerRequest),
                    RelatedEntityId = request.Id,
                    CreatedAt = now,
                });
            }

            db.Add(new OutboxEvent
            {
                Id = Guid.NewGuid(),
                EventType = "ReceivableReconciliationUpdated",
                Payload = JsonSerializer.Serialize(new
                {
                    requestId = request.Id,
                    requestCode = request.RequestCode,
                    statusBefore,
                    statusAfter = request.Status,
                    hasResolution = !string.IsNullOrWhiteSpace(request.ResolutionResult),
                    customerAccountId = request.CustomerAccountId,
                    actorUserId,
                    updatedAt = now,
                }, CamelCaseJson),
                RelatedEntityType = nameof(CustomerRequest),
                RelatedEntityId = request.Id,
                Status = "Pending",
                CreatedAt = now,
            });

            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = actorUserId,
                Action = "RespondReceivableReconciliation",
                EntityType = nameof(CustomerRequest),
                EntityId = request.Id,
                EntityCode = request.RequestCode,
                StatusBefore = statusBefore,
                StatusAfter = request.Status,
                Note = resolution ?? message,
                IpAddress = ipAddress,
                ChangesJson = JsonSerializer.Serialize(new
                {
                    before = new { status = statusBefore },
                    after = new
                    {
                        status = request.Status,
                        resolutionResult = request.ResolutionResult,
                        exchangeCount = exchanges.Count,
                        attachmentCount = savedAttachments.Count,
                    },
                }, CamelCaseJson),
                CreatedAt = now,
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var detail = await LoadDetailAsync(request.Id, cancellationToken);
            return new(StatusCodes.Status200OK, Data: detail);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            foreach (var attachment in savedAttachments)
            {
                try { storage.Delete(attachment.StoragePath); } catch { /* best effort */ }
            }

            throw;
        }
    }

    public async Task<ReceivableReconciliationOperationResult<ReceivableReconciliationFileDownload>> OpenAttachmentAsync(
        Guid requestId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var request = await db.Set<CustomerRequest>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                r => r.Id == requestId && r.RequestType == ReceivableReconciliationConstants.RequestType,
                cancellationToken);

        if (request is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "receivable_reconciliation.attachment_not_found",
                ErrorMessage: "Không tìm thấy tệp chứng từ.");
        }

        var attachment = StoredAttachments.FromJson(request.Attachments)
            .Concat(CustomerRequestExchanges.FromJson(request.Exchanges).SelectMany(e => e.Attachments))
            .FirstOrDefault(a => a.Id == attachmentId);

        if (attachment is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "receivable_reconciliation.attachment_not_found",
                ErrorMessage: "Không tìm thấy tệp chứng từ.");
        }

        var stream = storage.OpenRead(attachment.StoragePath);
        if (stream is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "receivable_reconciliation.attachment_not_found",
                ErrorMessage: "Tệp chứng từ không còn khả dụng.");
        }

        return new(StatusCodes.Status200OK, Data: new ReceivableReconciliationFileDownload(
            stream,
            string.IsNullOrWhiteSpace(attachment.ContentType) ? "application/octet-stream" : attachment.ContentType,
            attachment.FileName));
    }

    private async Task<ReceivableReconciliationDetailDto?> LoadDetailAsync(
        Guid requestId,
        CancellationToken cancellationToken)
    {
        var row = await db.Set<CustomerRequest>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                r => r.Id == requestId
                    && r.RequestType == ReceivableReconciliationConstants.RequestType
                    && r.RelatedEntityType == ReceivableReconciliationConstants.RelatedEntityType
                    && r.RelatedEntityId.HasValue,
                cancellationToken);

        if (row is null) return null;

        var info = await (
            from r in db.Set<Receivable>().AsNoTracking()
            join ps in db.Set<PaymentSheet>().AsNoTracking() on r.PaymentSheetId equals ps.Id
            join c in db.Set<Contract>().AsNoTracking() on ps.ContractId equals c.Id
            join p in db.Set<ProductionPeriod>().AsNoTracking() on ps.PeriodId equals p.Id
            join cust in db.Set<Customer>().AsNoTracking() on r.CustomerId equals cust.Id
            where r.Id == row.RelatedEntityId!.Value
            select new
            {
                Receivable = r,
                PaymentSheetCode = ps.Code,
                ContractCode = c.Code,
                PeriodName = p.PeriodName,
                CustomerCode = cust.Code,
                CustomerName = cust.Name,
            }).SingleOrDefaultAsync(cancellationToken);

        if (info is null) return null;

        var userIds = new[] { row.AssignedTo, row.ResolvedBy }
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var userNames = userIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Set<User>().AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);

        var now = clock.GetUtcNow();
        var effectiveStatus = ReceivableStatuses.Resolve(
            info.Receivable.RemainingAmount,
            info.Receivable.PaidAmount,
            info.Receivable.DueDate,
            now);

        var attachments = StoredAttachments.FromJson(row.Attachments)
            .Select(ToAttachmentDto)
            .ToList();

        var exchanges = CustomerRequestExchanges.FromJson(row.Exchanges)
            .OrderBy(e => e.CreatedAt)
            .Select(e => new ReceivableReconciliationExchangeDto(
                e.Id,
                e.AuthorType,
                e.AuthorId,
                e.AuthorName,
                e.Message,
                e.Attachments.Select(ToAttachmentDto).ToList(),
                e.CreatedAt))
            .ToList();

        return new ReceivableReconciliationDetailDto(
            Id: row.Id,
            RequestCode: row.RequestCode,
            CustomerId: row.CustomerId,
            CustomerCode: info.CustomerCode,
            CustomerName: info.CustomerName,
            ContactName: row.ContactName,
            ContactEmail: row.ContactEmail,
            ReceivableId: info.Receivable.Id,
            PaymentSheetId: info.Receivable.PaymentSheetId,
            PaymentSheetCode: info.PaymentSheetCode,
            ContractCode: info.ContractCode,
            PeriodName: info.PeriodName,
            TotalAmount: info.Receivable.TotalAmount,
            PaidAmount: info.Receivable.PaidAmount,
            RemainingAmount: info.Receivable.RemainingAmount,
            DueDate: info.Receivable.DueDate,
            ReceivableStatus: effectiveStatus,
            PaymentRecordReference: row.PaymentRecordReference,
            Content: row.Content,
            Status: row.Status,
            AssignedTo: row.AssignedTo,
            AssignedToName: row.AssignedTo.HasValue ? userNames.GetValueOrDefault(row.AssignedTo.Value) : null,
            ResolutionResult: row.ResolutionResult,
            ResolvedBy: row.ResolvedBy,
            ResolvedByName: row.ResolvedBy.HasValue ? userNames.GetValueOrDefault(row.ResolvedBy.Value) : null,
            ResolvedAt: row.ResolvedAt,
            Attachments: attachments,
            Exchanges: exchanges,
            CreatedAt: row.CreatedAt,
            UpdatedAt: row.UpdatedAt);
    }

    private static ReceivableReconciliationAttachmentDto ToAttachmentDto(StoredAttachment a) =>
        new(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt);
}
