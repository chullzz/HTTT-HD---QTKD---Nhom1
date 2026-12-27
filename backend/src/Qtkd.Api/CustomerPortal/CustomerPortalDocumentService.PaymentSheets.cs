using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.CustomerPortal;

public record PortalPendingPaymentSheetDto(
    decimal Subtotal,
    decimal TotalTax,
    decimal GrandTotal,
    bool IsAdjustment,
    IReadOnlyList<PortalPaymentSheetLineDto> Lines);

/// <summary>
/// Bảng thanh toán chờ Khách hàng đối soát trên Cổng khách hàng (UC-40, UC-52, UC-53, UC-54, TASK-90.1).
/// Chỉ xử lý bước đối soát trước trình duyệt (<c>WaitingCustomer</c>); bảng đang ở lượt ký mở từ trang Bảng thanh toán.
/// </summary>
public sealed partial class CustomerPortalDocumentService
{
    private const string PaymentSheetWaitingStatus = "WaitingCustomer";
    private const string PaymentSheetDisputedStatus = "CustomerDisputed";

    private async Task AppendPendingPaymentSheetsAsync(
        Guid customerId,
        string? actionTypeFilter,
        List<PortalPendingDocumentItemDto> items,
        CancellationToken cancellationToken)
    {
        string[] actions = [PortalPendingActions.Confirm, PortalPendingActions.Feedback];
        if (!string.IsNullOrWhiteSpace(actionTypeFilter)
            && !actions.Contains(actionTypeFilter.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        var rows = await (
            from ps in db.Set<PaymentSheet>().AsNoTracking()
            join c in db.Set<Contract>().AsNoTracking() on ps.ContractId equals c.Id
            join p in db.Set<ProductionPeriod>().AsNoTracking() on ps.PeriodId equals p.Id
            where ps.CustomerId == customerId && ps.Status == PaymentSheetWaitingStatus
            select new { Sheet = ps, ContractCode = c.Code, ContractStatus = c.Status, p.PeriodName })
            .ToListAsync(cancellationToken);

        items.AddRange(rows.Select(row => new PortalPendingDocumentItemDto(
            DocumentType: PortalDocumentTypes.PaymentSheet,
            DocumentId: row.Sheet.Id,
            DocumentCode: row.Sheet.Code,
            Title: row.PeriodName,
            ContractStatus: row.ContractStatus.ToString(),
            Status: PaymentSheetWaitingStatus,
            SentAt: row.Sheet.UpdatedAt ?? row.Sheet.CreatedAt,
            DueDate: null,
            Version: row.Sheet.Version,
            ContentVersion: row.Sheet.Version,
            AllowedActions: [.. actions],
            ParentContractId: row.Sheet.ContractId,
            ParentContractCode: row.ContractCode)));
    }

    private async Task<PortalOperationResult<PortalPendingDocumentDetailDto>> GetPendingPaymentSheetDetailAsync(
        Guid customerId,
        Guid sheetId,
        CancellationToken cancellationToken)
    {
        var row = await (
            from ps in db.Set<PaymentSheet>().AsNoTracking()
            join c in db.Set<Contract>().AsNoTracking() on ps.ContractId equals c.Id
            join p in db.Set<ProductionPeriod>().AsNoTracking() on ps.PeriodId equals p.Id
            join u in db.Set<User>().AsNoTracking() on ps.CreatedBy equals u.Id
            where ps.Id == sheetId && ps.CustomerId == customerId
            select new { Sheet = ps, Contract = c, Period = p, OwnerName = u.FullName })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return PaymentSheetNotFound<PortalPendingDocumentDetailDto>();
        }

        var sheet = row.Sheet;
        if (sheet.Status != PaymentSheetWaitingStatus)
        {
            return new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.document_not_pending",
                ErrorMessage: "Bảng thanh toán đã được xử lý hoặc không còn chờ quý khách đối soát.");
        }

        var lines = await CustomerPortalPaymentSheetsService.LoadLinesAsync(db, sheet.Id, cancellationToken);
        var feedbacks = await LoadFeedbackHistoryForDocumentAsync(
            customerId, PortalDocumentTypes.PaymentSheet, sheet.Id, sheet.Code, row.Period.PeriodName, cancellationToken);

        return new(StatusCodes.Status200OK, Data: new PortalPendingDocumentDetailDto(
            DocumentType: PortalDocumentTypes.PaymentSheet,
            DocumentId: sheet.Id,
            DocumentCode: sheet.Code,
            Title: row.Period.PeriodName,
            ContractStatus: row.Contract.Status.ToString(),
            CustomerConfirmationStatus: sheet.ReconciliationStatus ?? ReconciliationStatuses.PendingCustomerReconciliation,
            Status: PaymentSheetWaitingStatus,
            Version: sheet.Version,
            ContentVersion: sheet.Version,
            SentAt: sheet.UpdatedAt ?? sheet.CreatedAt,
            DueDate: null,
            EffectiveDate: row.Period.PeriodStart,
            ExpiryDate: row.Period.PeriodEnd,
            ContractValue: null,
            Currency: row.Contract.Currency,
            PaymentTerms: null,
            ServiceTerms: null,
            ChangeTypes: null,
            ParentContractId: row.Contract.Id,
            ParentContractCode: row.Contract.Code,
            ParentContractName: row.Contract.Name,
            OwnerName: row.OwnerName,
            // Mỗi lần gửi đối soát thêm một tệp mới, nên tệp của lần gửi hiện tại đứng đầu.
            Attachments: [.. CustomerVisibleAttachments(sheet).OrderByDescending(a => a.UploadedAt).Select(ToAttachmentDto)],
            AllowedActions: [PortalPendingActions.Confirm, PortalPendingActions.Feedback],
            FeedbackHistory: feedbacks,
            PaymentSheet: new PortalPendingPaymentSheetDto(
                sheet.Subtotal, sheet.TotalTax, sheet.GrandTotal, sheet.IsAdjustment, lines)));
    }

    private async Task<PortalOperationResult<PortalAttachmentDownload>> OpenPendingPaymentSheetAttachmentAsync(
        Guid customerId,
        Guid sheetId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var sheet = await db.Set<PaymentSheet>().AsNoTracking()
            .SingleOrDefaultAsync(
                ps => ps.Id == sheetId && ps.CustomerId == customerId && ps.Status == PaymentSheetWaitingStatus,
                cancellationToken);

        var attachment = sheet is null
            ? null
            : CustomerVisibleAttachments(sheet).SingleOrDefault(a => a.Id == attachmentId);
        var stream = attachment is null ? null : storage.OpenRead(attachment.StoragePath);
        if (attachment is null || stream is null)
        {
            return new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tệp đính kèm không còn khả dụng.");
        }

        return new(StatusCodes.Status200OK, Data: new PortalAttachmentDownload(
            stream,
            string.IsNullOrWhiteSpace(attachment.ContentType) ? "application/octet-stream" : attachment.ContentType,
            attachment.FileName));
    }

    private async Task<PortalOperationResult<ConfirmDocumentResponse>> ConfirmPaymentSheetAsync(
        Guid customerId,
        Guid customerAccountId,
        string? ipAddress,
        Guid sheetId,
        string idempotencyKey,
        string requestHash,
        int expectedVersion,
        string? note,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var sheet = await LockPaymentSheetAsync(customerId, sheetId, cancellationToken);

        // Hai yêu cầu cùng khóa chạy song song: yêu cầu đến sau chờ khóa dòng rồi nhận lại kết quả đã lưu.
        var existingKey = await FindIdempotencyKeyAsync(customerAccountId, idempotencyKey, cancellationToken);
        if (existingKey is not null)
        {
            return ResolveExistingIdempotency<ConfirmDocumentResponse>(existingKey, requestHash);
        }

        var failure = CheckPendingPaymentSheet<ConfirmDocumentResponse>(sheet, expectedVersion, "customer_portal.document_not_confirmable");
        if (failure is not null)
        {
            return failure;
        }

        var now = DateTimeOffset.UtcNow;
        var statusBefore = sheet!.Status;
        sheet.Status = PaymentSheetApprovalHandler.CustomerAgreedStatus;
        sheet.ReconciliationStatus = ReconciliationStatuses.Agreed;
        sheet.Version++;
        sheet.UpdatedAt = now;

        var response = new ConfirmDocumentResponse(
            DocumentType: PortalDocumentTypes.PaymentSheet,
            DocumentId: sheet.Id,
            DocumentCode: sheet.Code,
            ConfirmedBy: customerAccountId,
            ConfirmedAt: now,
            ConfirmedVersion: expectedVersion,
            Result: "Confirmed",
            NextStep: "Đã ghi nhận quý khách đồng ý Bảng thanh toán. Bộ phận Kế toán sẽ trình duyệt và gửi ký.");

        AddIdempotencyKey(customerAccountId, idempotencyKey, ConfirmActionType, requestHash, StatusCodes.Status200OK, response, now);
        db.Add(new Notification
        {
            Id = Guid.NewGuid(),
            RecipientUserId = sheet.CreatedBy,
            Title = $"Khách hàng đã đồng ý Bảng thanh toán {sheet.Code}",
            Message = $"Khách hàng đã xác nhận đối soát Bảng thanh toán {sheet.Code}. Bảng đủ điều kiện gửi duyệt.",
            NotificationType = "DocumentConfirmed",
            RelatedEntityType = nameof(PaymentSheet),
            RelatedEntityId = sheet.Id,
            CreatedAt = now,
        });
        db.Add(new OutboxEvent
        {
            Id = Guid.NewGuid(),
            EventType = "DocumentConfirmed",
            Payload = JsonSerializer.Serialize(new
            {
                documentType = PortalDocumentTypes.PaymentSheet,
                documentId = sheet.Id,
                documentCode = sheet.Code,
                customerId,
                customerAccountId,
                confirmedVersion = expectedVersion,
                confirmedAt = now,
                recipientUserId = sheet.CreatedBy,
            }, CamelCaseJson),
            RelatedEntityType = nameof(PaymentSheet),
            RelatedEntityId = sheet.Id,
            Status = "Pending",
            CreatedAt = now,
        });
        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            CustomerAccountId = customerAccountId,
            Action = ConfirmActionType,
            EntityType = nameof(PaymentSheet),
            EntityId = sheet.Id,
            EntityCode = sheet.Code,
            StatusBefore = statusBefore,
            StatusAfter = sheet.Status,
            Note = note,
            IpAddress = ipAddress,
            ChangesJson = JsonSerializer.Serialize(new
            {
                after = new
                {
                    reconciliationStatus = sheet.ReconciliationStatus,
                    confirmedBy = customerAccountId,
                    confirmedAt = now,
                    confirmedVersion = expectedVersion,
                },
            }, CamelCaseJson),
            CreatedAt = now,
        });

        if (!await TrySaveAsync(cancellationToken))
        {
            return IdempotencyKeyInUse<ConfirmDocumentResponse>();
        }

        await transaction.CommitAsync(cancellationToken);
        return new(StatusCodes.Status200OK, Data: response);
    }

    private async Task<PortalOperationResult<SubmitFeedbackResponse>> SubmitPaymentSheetFeedbackAsync(
        Guid customerId,
        Guid customerAccountId,
        string? ipAddress,
        Guid sheetId,
        string idempotencyKey,
        string requestHash,
        string feedbackType,
        string? targetSection,
        string content,
        int expectedVersion,
        IReadOnlyList<IFormFile> files,
        CancellationToken cancellationToken)
    {
        // Kiểm tra trước để không ghi tệp lên đĩa khi hồ sơ không hợp lệ.
        var precheck = await db.Set<PaymentSheet>().AsNoTracking()
            .SingleOrDefaultAsync(ps => ps.Id == sheetId && ps.CustomerId == customerId, cancellationToken);
        var precheckFailure = CheckPendingPaymentSheet<SubmitFeedbackResponse>(
            precheck, expectedVersion, "customer_portal.document_not_feedbackable");
        if (precheckFailure is not null)
        {
            return precheckFailure;
        }

        var now = DateTimeOffset.UtcNow;
        var savedAttachments = new List<StoredAttachment>();
        var committed = false;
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
            var sheet = await LockPaymentSheetAsync(customerId, sheetId, cancellationToken);

            var existingKey = await FindIdempotencyKeyAsync(customerAccountId, idempotencyKey, cancellationToken);
            if (existingKey is not null)
            {
                return ResolveExistingIdempotency<SubmitFeedbackResponse>(existingKey, requestHash);
            }

            var failure = CheckPendingPaymentSheet<SubmitFeedbackResponse>(sheet, expectedVersion, "customer_portal.document_not_feedbackable");
            if (failure is not null)
            {
                return failure;
            }

            // Mã YC dùng chung chuỗi với UC-51, UC-56 nên cùng khóa tuần tự.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(6006051)", cancellationToken);
            var prefix = $"YC-{now.Year}-";
            var sequence = await db.Set<CustomerRequest>()
                .CountAsync(r => r.RequestCode.StartsWith(prefix), cancellationToken) + 1;

            var request = new CustomerRequest
            {
                Id = Guid.NewGuid(),
                RequestCode = $"{prefix}{sequence:D4}",
                RequestType = DocumentFeedbackRequestType,
                CustomerAccountId = customerAccountId,
                CustomerId = customerId,
                RelatedEntityType = PortalDocumentTypes.PaymentSheet,
                RelatedEntityId = sheet!.Id,
                Reason = string.IsNullOrWhiteSpace(targetSection) ? feedbackType : $"{feedbackType} — {targetSection}",
                Content = content,
                Attachments = StoredAttachments.ToJson(savedAttachments),
                Status = SubmittedStatus,
                CreatedAt = now,
            };
            db.Add(request);

            var statusBefore = sheet.Status;
            sheet.Status = PaymentSheetDisputedStatus;
            sheet.ReconciliationStatus = ReconciliationStatuses.Disputed;
            sheet.Version++;
            sheet.UpdatedAt = now;

            var response = new SubmitFeedbackResponse(
                Id: request.Id,
                RequestCode: request.RequestCode,
                Status: request.Status,
                DocumentType: PortalDocumentTypes.PaymentSheet,
                DocumentId: sheet.Id,
                DocumentCode: sheet.Code,
                FeedbackType: feedbackType,
                TargetSection: targetSection,
                Content: content,
                CreatedAt: now,
                Attachments: [.. savedAttachments.Select(ToAttachmentDto)]);

            AddIdempotencyKey(customerAccountId, idempotencyKey, FeedbackActionType, requestHash, StatusCodes.Status201Created, response, now);
            db.Add(new Notification
            {
                Id = Guid.NewGuid(),
                RecipientUserId = sheet.CreatedBy,
                Title = $"Khách hàng báo sai Bảng thanh toán {sheet.Code}",
                Message = $"Khách hàng gửi phản hồi báo sai cho Bảng thanh toán {sheet.Code} (Mã tiếp nhận {request.RequestCode}).",
                NotificationType = "DocumentFeedbackSubmitted",
                RelatedEntityType = nameof(CustomerRequest),
                RelatedEntityId = request.Id,
                CreatedAt = now,
            });
            db.Add(new OutboxEvent
            {
                Id = Guid.NewGuid(),
                EventType = "DocumentFeedbackSubmitted",
                Payload = JsonSerializer.Serialize(new
                {
                    requestId = request.Id,
                    requestCode = request.RequestCode,
                    documentType = PortalDocumentTypes.PaymentSheet,
                    documentId = sheet.Id,
                    documentCode = sheet.Code,
                    customerId,
                    customerAccountId,
                    feedbackType,
                    targetSection,
                    recipientUserId = sheet.CreatedBy,
                    createdAt = now,
                }, CamelCaseJson),
                RelatedEntityType = nameof(CustomerRequest),
                RelatedEntityId = request.Id,
                Status = "Pending",
                CreatedAt = now,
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
                Note = request.Reason,
                IpAddress = ipAddress,
                ChangesJson = JsonSerializer.Serialize(new
                {
                    after = new
                    {
                        requestCode = request.RequestCode,
                        documentType = PortalDocumentTypes.PaymentSheet,
                        documentId = sheet.Id,
                        documentCode = sheet.Code,
                        feedbackType,
                        targetSection,
                        content,
                        attachmentCount = savedAttachments.Count,
                    },
                }, CamelCaseJson),
                CreatedAt = now,
            });
            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                CustomerAccountId = customerAccountId,
                Action = "MarkPaymentSheetDisputed",
                EntityType = nameof(PaymentSheet),
                EntityId = sheet.Id,
                EntityCode = sheet.Code,
                StatusBefore = statusBefore,
                StatusAfter = sheet.Status,
                Note = $"Phản hồi {request.RequestCode}",
                IpAddress = ipAddress,
                CreatedAt = now,
            });

            if (!await TrySaveAsync(cancellationToken))
            {
                return IdempotencyKeyInUse<SubmitFeedbackResponse>();
            }

            await transaction.CommitAsync(cancellationToken);
            committed = true;
            return new(StatusCodes.Status201Created, Data: response);
        }
        finally
        {
            if (!committed)
            {
                DeleteFiles(savedAttachments);
            }
        }
    }

    private Task<PaymentSheet?> LockPaymentSheetAsync(Guid customerId, Guid sheetId, CancellationToken cancellationToken) =>
        db.Set<PaymentSheet>()
            .FromSqlInterpolated($"SELECT * FROM payment_sheets WHERE id = {sheetId} AND customer_id = {customerId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

    private static PortalOperationResult<T>? CheckPendingPaymentSheet<T>(
        PaymentSheet? sheet,
        int expectedVersion,
        string notPendingErrorCode)
    {
        if (sheet is null)
        {
            return PaymentSheetNotFound<T>();
        }

        if (sheet.Status != PaymentSheetWaitingStatus)
        {
            return new(StatusCodes.Status409Conflict, ErrorCode: notPendingErrorCode,
                ErrorMessage: "Bảng thanh toán đã được xử lý hoặc không còn chờ quý khách đối soát.");
        }

        return sheet.Version == expectedVersion
            ? null
            : new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.version_mismatch",
                ErrorMessage: "Bảng thanh toán đã thay đổi phiên bản. Vui lòng tải lại bản mới nhất.");
    }

    private static PortalOperationResult<T> PaymentSheetNotFound<T>() =>
        new(StatusCodes.Status404NotFound, ErrorCode: "customer_portal.document_not_found",
            ErrorMessage: "Hồ sơ không tồn tại hoặc không thuộc quyền truy cập của quý khách.");

    /// <summary>Trả <c>false</c> khi cùng Idempotency-Key vừa được dùng cho một hồ sơ khác chạy song song.</summary>
    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return false;
        }
    }

    private static PortalOperationResult<T> IdempotencyKeyInUse<T>() =>
        new(StatusCodes.Status409Conflict, ErrorCode: "customer_portal.idempotency_conflict",
            ErrorMessage: "Khóa chống gửi trùng đã được sử dụng cho một yêu cầu khác.");

    private static IEnumerable<StoredAttachment> CustomerVisibleAttachments(PaymentSheet sheet) =>
        StoredAttachments.FromJson(sheet.Attachments).Where(AttachmentVisibilities.IsCustomerVisible);

    private void AddIdempotencyKey<T>(
        Guid customerAccountId,
        string idempotencyKey,
        string actionType,
        string requestHash,
        int statusCode,
        T response,
        DateTimeOffset createdAt) =>
        db.Add(new CustomerPortalIdempotencyKey
        {
            Id = Guid.NewGuid(),
            CustomerAccountId = customerAccountId,
            IdempotencyKey = idempotencyKey,
            ActionType = actionType,
            RequestHash = requestHash,
            StatusCode = statusCode,
            ResponseJson = JsonSerializer.Serialize(response, CamelCaseJson),
            CreatedAt = createdAt,
        });
}
