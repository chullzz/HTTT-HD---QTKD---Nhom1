using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Attachments;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.CustomerPortal;

public sealed record PortalReceivableSummaryDto(
    decimal TotalReceivable,
    decimal TotalPaid,
    decimal TotalRemaining,
    decimal OverdueAmount,
    int OverdueCount,
    int DueSoonCount,
    DateTimeOffset? NextDueDate,
    int TotalCount);

public sealed record PortalReceivablePaymentSheetOptionDto(
    Guid PaymentSheetId,
    string PaymentSheetCode,
    Guid ReceivableId,
    string ContractCode,
    string PeriodName);

public sealed record PortalReceivableListItemDto(
    Guid Id,
    Guid PaymentSheetId,
    string PaymentSheetCode,
    Guid ContractId,
    string ContractCode,
    string ContractName,
    Guid PeriodId,
    string PeriodName,
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    DateTimeOffset DueDate,
    string Status,
    int PaymentCount,
    DateTimeOffset? LastPaidAt,
    int OpenReconciliationCount);

public sealed record PortalReceivablesListResponse(
    PortalReceivableSummaryDto Summary,
    IReadOnlyList<PortalReceivableListItemDto> Items,
    IReadOnlyList<PortalReceivablePaymentSheetOptionDto> PaymentSheetOptions);

public sealed record PortalReceivableAttachmentDto(
    Guid Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset UploadedAt);

public sealed record PortalReceivablePaymentRecordDto(
    Guid? Id,
    string ReferenceKey,
    DateTimeOffset PaidAt,
    decimal Amount,
    string? Method,
    string? DocumentNumber,
    string? Note,
    DateTimeOffset? RecordedAt,
    IReadOnlyList<PortalReceivableAttachmentDto> Attachments);

public sealed record PortalReconciliationExchangeDto(
    Guid Id,
    string AuthorType,
    string AuthorName,
    string Message,
    IReadOnlyList<PortalReceivableAttachmentDto> Attachments,
    DateTimeOffset CreatedAt);

public sealed record PortalReconciliationRequestSummaryDto(
    Guid Id,
    string RequestCode,
    Guid ReceivableId,
    Guid PaymentSheetId,
    string PaymentSheetCode,
    string? PaymentRecordReference,
    string Content,
    string Status,
    string? AssignedToName,
    string? ResolutionResult,
    DateTimeOffset? ResolvedAt,
    int AttachmentCount,
    int ExchangeCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record PortalReconciliationRequestDetailDto(
    Guid Id,
    string RequestCode,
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
    string? AssignedToName,
    string? ResolutionResult,
    string? ResolvedByName,
    DateTimeOffset? ResolvedAt,
    IReadOnlyList<PortalReceivableAttachmentDto> Attachments,
    IReadOnlyList<PortalReconciliationExchangeDto> Exchanges,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record PortalReconciliationRequestListResponse(
    IReadOnlyList<PortalReconciliationRequestSummaryDto> Items,
    int TotalCount);

public sealed record PortalReceivableDetailDto(
    Guid Id,
    Guid PaymentSheetId,
    string PaymentSheetCode,
    string PaymentSheetStatus,
    Guid ContractId,
    string ContractCode,
    string ContractName,
    Guid PeriodId,
    string PeriodName,
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    DateTimeOffset DueDate,
    string Status,
    int TotalPaymentCount,
    IReadOnlyList<PortalReceivablePaymentRecordDto> Payments,
    IReadOnlyList<PortalReconciliationRequestSummaryDto> ReconciliationRequests);

public sealed record SubmitReceivableReconciliationInput(
    Guid? ReceivableId,
    Guid? PaymentSheetId,
    string? PaymentRecordReference,
    string? Content,
    IReadOnlyList<IFormFile>? Files);

public sealed record AddCustomerReconciliationMessageInput(
    string? Message,
    IReadOnlyList<IFormFile>? Files);

/// <summary>
/// Cổng khách hàng: Xem công nợ &amp; lịch sử thanh toán (UC-62, PB-63)
/// và Gửi / theo dõi đề nghị đối chiếu công nợ hoặc bổ sung chứng từ thanh toán (UC-63, PB-64; TASK-97).
/// Dữ liệu luôn lọc theo <see cref="ICurrentCustomer.CustomerId"/> (ADR 0010).
/// </summary>
public sealed class CustomerPortalReceivablesService(
    AppDbContext db,
    IAttachmentStorage storage,
    TimeProvider clock)
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string SubmitActionType = "SubmitReceivableReconciliation";
    private const string ReplyActionType = "ReplyReceivableReconciliation";
    private static readonly JsonSerializerOptions CamelCaseJson = new(JsonSerializerDefaults.Web);

    private static readonly string[] AllowedReceivableStatuses =
    [
        ReceivableStatuses.Outstanding,
        ReceivableStatuses.PartiallyPaid,
        ReceivableStatuses.Overdue,
        ReceivableStatuses.Settled,
    ];

    public async Task<PortalOperationResult<PortalReceivablesListResponse>> ListAsync(
        Guid customerId,
        string? fromDateRaw,
        string? toDateRaw,
        Guid? paymentSheetId,
        string? statusRaw,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var fromDay = ParseOptionalDate(fromDateRaw, "fromDate", "Từ ngày không đúng định dạng yyyy-MM-dd.", errors);
        var toDay = ParseOptionalDate(toDateRaw, "toDate", "Đến ngày không đúng định dạng yyyy-MM-dd.", errors);
        if (fromDay.HasValue && toDay.HasValue && fromDay.Value > toDay.Value)
        {
            errors["fromDate"] = ["Từ ngày không được sau đến ngày."];
        }

        string? normalizedStatus = null;
        if (!string.IsNullOrWhiteSpace(statusRaw))
        {
            normalizedStatus = AllowedReceivableStatuses.FirstOrDefault(
                s => string.Equals(s, statusRaw.Trim(), StringComparison.OrdinalIgnoreCase));
            if (normalizedStatus is null)
            {
                errors["status"] = ["Trạng thái công nợ không hợp lệ."];
            }
        }

        if (errors.Count > 0)
        {
            return ValidationError<PortalReceivablesListResponse>("Bộ lọc công nợ không hợp lệ.", errors);
        }

        var now = clock.GetUtcNow();
        var todayVn = ReceivableStatuses.TodayInVietnam(now);

        var rows = await (
            from r in db.Set<Receivable>().AsNoTracking()
            join ps in db.Set<PaymentSheet>().AsNoTracking() on r.PaymentSheetId equals ps.Id
            join c in db.Set<Contract>().AsNoTracking() on ps.ContractId equals c.Id
            join p in db.Set<ProductionPeriod>().AsNoTracking() on ps.PeriodId equals p.Id
            where r.CustomerId == customerId
            select new
            {
                Receivable = r,
                PaymentSheetCode = ps.Code,
                ContractId = c.Id,
                ContractCode = c.Code,
                ContractName = c.Name,
                PeriodId = p.Id,
                PeriodName = p.PeriodName,
                PeriodStart = p.PeriodStart,
                PeriodEnd = p.PeriodEnd,
            }).ToListAsync(cancellationToken);

        var paymentSheetOptions = rows
            .OrderByDescending(x => x.Receivable.DueDate)
            .ThenByDescending(x => x.PaymentSheetCode, StringComparer.Ordinal)
            .Select(x => new PortalReceivablePaymentSheetOptionDto(
                x.Receivable.PaymentSheetId,
                x.PaymentSheetCode,
                x.Receivable.Id,
                x.ContractCode,
                x.PeriodName))
            .ToList();

        var receivableIds = rows.Select(x => x.Receivable.Id).ToList();
        var openRequestCounts = receivableIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await db.Set<CustomerRequest>()
                .AsNoTracking()
                .Where(cr => cr.CustomerId == customerId
                    && cr.RequestType == ReceivableReconciliationConstants.RequestType
                    && cr.RelatedEntityType == ReceivableReconciliationConstants.RelatedEntityType
                    && cr.RelatedEntityId.HasValue
                    && receivableIds.Contains(cr.RelatedEntityId.Value)
                    && (cr.Status == ReceivableReconciliationConstants.StatusSubmitted
                        || cr.Status == ReceivableReconciliationConstants.StatusInProgress))
                .GroupBy(cr => cr.RelatedEntityId!.Value)
                .Select(g => new { ReceivableId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.ReceivableId, x => x.Count, cancellationToken);

        var items = new List<PortalReceivableListItemDto>();
        foreach (var row in rows)
        {
            var r = row.Receivable;
            var effectiveStatus = ReceivableStatuses.Resolve(r.RemainingAmount, r.PaidAmount, r.DueDate, now);
            var dueDay = ReceivableStatuses.ToDueDay(r.DueDate);

            if (paymentSheetId.HasValue && r.PaymentSheetId != paymentSheetId.Value) continue;
            if (fromDay.HasValue && dueDay < fromDay.Value) continue;
            if (toDay.HasValue && dueDay > toDay.Value) continue;
            if (normalizedStatus is not null && !string.Equals(effectiveStatus, normalizedStatus, StringComparison.Ordinal))
                continue;

            var parsedPayments = ReceivablePaymentRecordParser.Parse(r.PaymentRecords);
            DateTimeOffset? lastPaidAt = parsedPayments.Count > 0 && parsedPayments[0].PaidAt > DateTimeOffset.MinValue
                ? parsedPayments[0].PaidAt
                : null;

            items.Add(new PortalReceivableListItemDto(
                Id: r.Id,
                PaymentSheetId: r.PaymentSheetId,
                PaymentSheetCode: row.PaymentSheetCode,
                ContractId: row.ContractId,
                ContractCode: row.ContractCode,
                ContractName: row.ContractName,
                PeriodId: row.PeriodId,
                PeriodName: row.PeriodName,
                PeriodStart: row.PeriodStart,
                PeriodEnd: row.PeriodEnd,
                TotalAmount: r.TotalAmount,
                PaidAmount: r.PaidAmount,
                RemainingAmount: r.RemainingAmount,
                DueDate: r.DueDate,
                Status: effectiveStatus,
                PaymentCount: parsedPayments.Count,
                LastPaidAt: lastPaidAt,
                OpenReconciliationCount: openRequestCounts.GetValueOrDefault(r.Id)));
        }

        var ordered = items
            .OrderBy(i => i.Status == ReceivableStatuses.Overdue ? 0 : i.RemainingAmount > 0 ? 1 : 2)
            .ThenBy(i => i.RemainingAmount > 0 ? i.DueDate : DateTimeOffset.MaxValue)
            .ThenByDescending(i => i.DueDate)
            .ToList();

        var dueSoonLimit = todayVn.AddDays(7);
        var nextDue = ordered
            .Where(i => i.RemainingAmount > 0)
            .OrderBy(i => i.DueDate)
            .Select(i => (DateTimeOffset?)i.DueDate)
            .FirstOrDefault();

        var summary = new PortalReceivableSummaryDto(
            TotalReceivable: ordered.Sum(i => i.TotalAmount),
            TotalPaid: ordered.Sum(i => i.PaidAmount),
            TotalRemaining: ordered.Sum(i => i.RemainingAmount),
            OverdueAmount: ordered.Where(i => i.Status == ReceivableStatuses.Overdue).Sum(i => i.RemainingAmount),
            OverdueCount: ordered.Count(i => i.Status == ReceivableStatuses.Overdue),
            DueSoonCount: ordered.Count(i =>
                i.RemainingAmount > 0
                && i.Status != ReceivableStatuses.Overdue
                && ReceivableStatuses.ToDueDay(i.DueDate) <= dueSoonLimit),
            NextDueDate: nextDue,
            TotalCount: ordered.Count);

        return new(StatusCodes.Status200OK, Data: new PortalReceivablesListResponse(summary, ordered, paymentSheetOptions));
    }

    public async Task<PortalOperationResult<PortalReceivableDetailDto>> GetDetailAsync(
        Guid customerId,
        Guid receivableId,
        string? paidFromRaw,
        string? paidToRaw,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var paidFrom = ParseOptionalDate(paidFromRaw, "paidFrom", "Từ ngày ghi nhận không đúng định dạng yyyy-MM-dd.", errors);
        var paidTo = ParseOptionalDate(paidToRaw, "paidTo", "Đến ngày ghi nhận không đúng định dạng yyyy-MM-dd.", errors);
        if (paidFrom.HasValue && paidTo.HasValue && paidFrom.Value > paidTo.Value)
        {
            errors["paidFrom"] = ["Từ ngày ghi nhận không được sau đến ngày ghi nhận."];
        }

        if (errors.Count > 0)
        {
            return ValidationError<PortalReceivableDetailDto>("Bộ lọc lịch sử thanh toán không hợp lệ.", errors);
        }

        var row = await (
            from r in db.Set<Receivable>().AsNoTracking()
            join ps in db.Set<PaymentSheet>().AsNoTracking() on r.PaymentSheetId equals ps.Id
            join c in db.Set<Contract>().AsNoTracking() on ps.ContractId equals c.Id
            join p in db.Set<ProductionPeriod>().AsNoTracking() on ps.PeriodId equals p.Id
            where r.Id == receivableId && r.CustomerId == customerId
            select new
            {
                Receivable = r,
                PaymentSheetCode = ps.Code,
                PaymentSheetStatus = ps.Status,
                ContractId = c.Id,
                ContractCode = c.Code,
                ContractName = c.Name,
                PeriodId = p.Id,
                PeriodName = p.PeriodName,
                PeriodStart = p.PeriodStart,
                PeriodEnd = p.PeriodEnd,
            }).SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.receivable_not_found",
                ErrorMessage: "Khoản công nợ không tồn tại hoặc không thuộc quyền truy cập của quý khách.");
        }

        var now = clock.GetUtcNow();
        var rEntity = row.Receivable;
        var effectiveStatus = ReceivableStatuses.Resolve(rEntity.RemainingAmount, rEntity.PaidAmount, rEntity.DueDate, now);

        var allPayments = ReceivablePaymentRecordParser.Parse(rEntity.PaymentRecords);
        var filteredPayments = allPayments
            .Where(p => (!paidFrom.HasValue || p.PaidDay >= paidFrom.Value)
                && (!paidTo.HasValue || p.PaidDay <= paidTo.Value))
            .Select(p => new PortalReceivablePaymentRecordDto(
                Id: p.Id,
                ReferenceKey: p.ReferenceKey,
                PaidAt: p.PaidAt,
                Amount: p.Amount,
                Method: p.Method,
                DocumentNumber: p.DocumentNumber,
                Note: p.Note,
                RecordedAt: p.RecordedAt,
                Attachments: p.Attachments
                    .Where(AttachmentVisibilities.IsCustomerVisible)
                    .Select(ToAttachmentDto)
                    .ToList()))
            .ToList();

        var requests = await ListReconciliationRequestSummariesAsync(
            customerId,
            requestCode: null,
            receivableId: rEntity.Id,
            paymentSheetId: null,
            status: null,
            cancellationToken);

        return new(StatusCodes.Status200OK, Data: new PortalReceivableDetailDto(
            Id: rEntity.Id,
            PaymentSheetId: rEntity.PaymentSheetId,
            PaymentSheetCode: row.PaymentSheetCode,
            PaymentSheetStatus: row.PaymentSheetStatus,
            ContractId: row.ContractId,
            ContractCode: row.ContractCode,
            ContractName: row.ContractName,
            PeriodId: row.PeriodId,
            PeriodName: row.PeriodName,
            PeriodStart: row.PeriodStart,
            PeriodEnd: row.PeriodEnd,
            TotalAmount: rEntity.TotalAmount,
            PaidAmount: rEntity.PaidAmount,
            RemainingAmount: rEntity.RemainingAmount,
            DueDate: rEntity.DueDate,
            Status: effectiveStatus,
            TotalPaymentCount: allPayments.Count,
            Payments: filteredPayments,
            ReconciliationRequests: requests));
    }

    public async Task<PortalOperationResult<PortalAttachmentDownload>> OpenPaymentAttachmentAsync(
        Guid customerId,
        Guid receivableId,
        string paymentKey,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var receivable = await db.Set<Receivable>()
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == receivableId && r.CustomerId == customerId, cancellationToken);

        if (receivable is null)
        {
            return AttachmentNotFound();
        }

        var payments = ReceivablePaymentRecordParser.Parse(receivable.PaymentRecords);
        var payment = ReceivablePaymentRecordParser.FindByReference(payments, paymentKey);
        if (payment is null)
        {
            return AttachmentNotFound();
        }

        var attachment = payment.Attachments.SingleOrDefault(
            a => a.Id == attachmentId && AttachmentVisibilities.IsCustomerVisible(a));
        if (attachment is null)
        {
            return AttachmentNotFound();
        }

        var stream = storage.OpenRead(attachment.StoragePath);
        if (stream is null)
        {
            return AttachmentNotFound();
        }

        return new(StatusCodes.Status200OK, Data: new PortalAttachmentDownload(
            stream,
            string.IsNullOrWhiteSpace(attachment.ContentType) ? "application/octet-stream" : attachment.ContentType,
            attachment.FileName));
    }

    public async Task<PortalOperationResult<PortalReconciliationRequestDetailDto>> SubmitReconciliationAsync(
        Guid customerId,
        Guid customerAccountId,
        string? ipAddress,
        string? idempotencyKeyRaw,
        SubmitReceivableReconciliationInput input,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var idempotencyKey = idempotencyKeyRaw?.Trim();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            errors["idempotencyKey"] = ["Thiếu khóa chống gửi trùng (Idempotency-Key)."];
        }
        else if (idempotencyKey.Length > 128)
        {
            errors["idempotencyKey"] = ["Khóa chống gửi trùng tối đa 128 ký tự."];
        }

        if (!input.ReceivableId.HasValue && !input.PaymentSheetId.HasValue)
        {
            errors["receivableId"] = ["Vui lòng chọn khoản công nợ hoặc bảng thanh toán liên quan."];
        }

        var content = input.Content?.Trim();
        if (string.IsNullOrWhiteSpace(content))
        {
            errors["content"] = ["Vui lòng nhập nội dung đề nghị đối chiếu công nợ hoặc bổ sung chứng từ."];
        }
        else if (content.Length > ReceivableReconciliationConstants.MaxContentLength)
        {
            errors["content"] = [$"Nội dung đề nghị tối đa {ReceivableReconciliationConstants.MaxContentLength} ký tự."];
        }

        var paymentRef = string.IsNullOrWhiteSpace(input.PaymentRecordReference)
            ? null
            : input.PaymentRecordReference.Trim();
        if (paymentRef is not null && paymentRef.Length > ReceivableReconciliationConstants.MaxPaymentReferenceLength)
        {
            errors["paymentRecordReference"] = [$"Tham chiếu giao dịch tối đa {ReceivableReconciliationConstants.MaxPaymentReferenceLength} ký tự."];
        }

        var files = input.Files ?? [];
        ReceivableAttachmentValidator.ValidateFiles(files, errors);

        if (errors.Count > 0)
        {
            return ValidationError<PortalReconciliationRequestDetailDto>("Thông tin đề nghị đối chiếu công nợ chưa đầy đủ hoặc không hợp lệ.", errors);
        }

        var filesFingerprint = await ReceivableAttachmentValidator.ComputeFilesFingerprintAsync(files, cancellationToken);
        var requestHash = ReceivableAttachmentValidator.ComputeSha256(
            $"{SubmitActionType}|{customerId:N}|{input.ReceivableId?.ToString("N") ?? string.Empty}|{input.PaymentSheetId?.ToString("N") ?? string.Empty}|{paymentRef ?? string.Empty}|{content}|{filesFingerprint}");

        // Kiểm tra trước quyền sở hữu & tính khớp tham chiếu để không lưu tệp rác khi tham chiếu sai.
        var precheck = await ResolveCustomerReceivableAsync(
            customerId, input.ReceivableId, input.PaymentSheetId, paymentRef, cancellationToken);
        if (precheck.Error is not null)
        {
            return precheck.Error;
        }

        var savedAttachments = new List<StoredAttachment>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // Dùng chung khóa advisory với SubmitServiceRegistration / SubmitFeedback / SubmitChangeRequest để tuần tự hóa Idempotency-Key và cấp mã YC-YYYY-NNNN duy nhất.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(6006051)", cancellationToken);

            var existingKey = await db.Set<CustomerPortalIdempotencyKey>()
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    k => k.CustomerAccountId == customerAccountId && k.IdempotencyKey == idempotencyKey!,
                    cancellationToken);

            if (existingKey is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ResolveExistingIdempotency<PortalReconciliationRequestDetailDto>(
                    existingKey, SubmitActionType, requestHash);
            }

            var resolved = await ResolveCustomerReceivableAsync(
                customerId, input.ReceivableId, input.PaymentSheetId, paymentRef, cancellationToken);
            if (resolved.Error is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return resolved.Error;
            }

            var target = resolved.Target!;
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
                    UploadedById: customerAccountId,
                    UploadedAt: now,
                    Visibility: AttachmentVisibilities.Customer));
            }

            var prefix = $"YC-{now.Year}-";
            var sequence = await db.Set<CustomerRequest>()
                .CountAsync(r => r.RequestCode.StartsWith(prefix), cancellationToken) + 1;
            var requestCode = $"{prefix}{sequence:D4}";

            var accountingRecipients = await FindAccountingRecipientsAsync(target.PaymentSheetCreatedBy, cancellationToken);
            var assignedTo = accountingRecipients.AssignedUserId;
            var assignedToName = accountingRecipients.AssignedUserName;

            var accountInfo = await db.Set<CustomerAccount>()
                .AsNoTracking()
                .Where(a => a.Id == customerAccountId)
                .Select(a => new { a.CompanyName, a.TaxCode, a.ContactName, a.Email })
                .SingleOrDefaultAsync(cancellationToken);

            var request = new CustomerRequest
            {
                Id = Guid.NewGuid(),
                RequestCode = requestCode,
                RequestType = ReceivableReconciliationConstants.RequestType,
                CustomerAccountId = customerAccountId,
                CustomerId = customerId,
                CompanyName = accountInfo?.CompanyName,
                TaxCode = accountInfo?.TaxCode,
                ContactName = accountInfo?.ContactName,
                ContactEmail = accountInfo?.Email,
                RelatedEntityType = ReceivableReconciliationConstants.RelatedEntityType,
                RelatedEntityId = target.Receivable.Id,
                PaymentRecordReference = target.MatchedPaymentReference,
                Content = content!,
                Status = ReceivableReconciliationConstants.StatusSubmitted,
                AssignedTo = assignedTo,
                Attachments = StoredAttachments.ToJson(savedAttachments),
                Exchanges = "[]",
                CreatedAt = now,
            };
            db.Add(request);

            var effectiveReceivableStatus = ReceivableStatuses.Resolve(
                target.Receivable.RemainingAmount,
                target.Receivable.PaidAmount,
                target.Receivable.DueDate,
                now);

            var response = new PortalReconciliationRequestDetailDto(
                Id: request.Id,
                RequestCode: request.RequestCode,
                ReceivableId: target.Receivable.Id,
                PaymentSheetId: target.Receivable.PaymentSheetId,
                PaymentSheetCode: target.PaymentSheetCode,
                ContractCode: target.ContractCode,
                PeriodName: target.PeriodName,
                TotalAmount: target.Receivable.TotalAmount,
                PaidAmount: target.Receivable.PaidAmount,
                RemainingAmount: target.Receivable.RemainingAmount,
                DueDate: target.Receivable.DueDate,
                ReceivableStatus: effectiveReceivableStatus,
                PaymentRecordReference: request.PaymentRecordReference,
                Content: request.Content,
                Status: request.Status,
                AssignedToName: assignedToName,
                ResolutionResult: null,
                ResolvedByName: null,
                ResolvedAt: null,
                Attachments: savedAttachments.Select(ToAttachmentDto).ToList(),
                Exchanges: [],
                CreatedAt: request.CreatedAt,
                UpdatedAt: request.UpdatedAt);

            db.Add(new CustomerPortalIdempotencyKey
            {
                Id = Guid.NewGuid(),
                CustomerAccountId = customerAccountId,
                IdempotencyKey = idempotencyKey!,
                ActionType = SubmitActionType,
                RequestHash = requestHash,
                StatusCode = StatusCodes.Status201Created,
                ResponseJson = JsonSerializer.Serialize(response, CamelCaseJson),
                CreatedAt = now,
            });

            foreach (var recipientUserId in accountingRecipients.RecipientUserIds)
            {
                db.Add(new Notification
                {
                    Id = Guid.NewGuid(),
                    RecipientUserId = recipientUserId,
                    Title = $"Đề nghị đối chiếu công nợ {request.RequestCode} ({target.PaymentSheetCode})",
                    Message = $"Khách hàng gửi đề nghị đối chiếu công nợ / bổ sung chứng từ cho Bảng thanh toán {target.PaymentSheetCode} (Mã yêu cầu {request.RequestCode}).",
                    NotificationType = "ReceivableReconciliationRequested",
                    RelatedEntityType = nameof(CustomerRequest),
                    RelatedEntityId = request.Id,
                    CreatedAt = now,
                });
            }

            db.Add(new OutboxEvent
            {
                Id = Guid.NewGuid(),
                EventType = "ReceivableReconciliationRequested",
                Payload = JsonSerializer.Serialize(new
                {
                    requestId = request.Id,
                    requestCode = request.RequestCode,
                    receivableId = target.Receivable.Id,
                    paymentSheetId = target.Receivable.PaymentSheetId,
                    paymentSheetCode = target.PaymentSheetCode,
                    paymentRecordReference = request.PaymentRecordReference,
                    customerId,
                    customerAccountId,
                    assignedTo,
                    recipientUserIds = accountingRecipients.RecipientUserIds,
                    attachmentCount = savedAttachments.Count,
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
                Action = SubmitActionType,
                EntityType = nameof(CustomerRequest),
                EntityId = request.Id,
                EntityCode = request.RequestCode,
                StatusAfter = request.Status,
                IpAddress = ipAddress,
                ChangesJson = JsonSerializer.Serialize(new
                {
                    after = new
                    {
                        requestCode = request.RequestCode,
                        receivableId = target.Receivable.Id,
                        paymentSheetId = target.Receivable.PaymentSheetId,
                        paymentSheetCode = target.PaymentSheetCode,
                        paymentRecordReference = request.PaymentRecordReference,
                        attachmentCount = savedAttachments.Count,
                    },
                }, CamelCaseJson),
                CreatedAt = now,
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new(StatusCodes.Status201Created, Data: response);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await transaction.RollbackAsync(cancellationToken);
            DeleteFiles(savedAttachments);
            db.ChangeTracker.Clear();

            var racedKey = await db.Set<CustomerPortalIdempotencyKey>()
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    k => k.CustomerAccountId == customerAccountId && k.IdempotencyKey == idempotencyKey!,
                    cancellationToken);
            if (racedKey is not null)
            {
                return ResolveExistingIdempotency<PortalReconciliationRequestDetailDto>(
                    racedKey, SubmitActionType, requestHash);
            }

            return new(StatusCodes.Status409Conflict,
                ErrorCode: "customer_portal.concurrency_conflict",
                ErrorMessage: "Yêu cầu đang được xử lý đồng thời. Vui lòng thử lại.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            DeleteFiles(savedAttachments);
            throw;
        }
    }

    public async Task<PortalOperationResult<PortalReconciliationRequestListResponse>> ListReconciliationRequestsAsync(
        Guid customerId,
        string? requestCode,
        Guid? receivableId,
        Guid? paymentSheetId,
        string? statusRaw,
        CancellationToken cancellationToken)
    {
        string? normalizedStatus = null;
        if (!string.IsNullOrWhiteSpace(statusRaw))
        {
            normalizedStatus = ReceivableReconciliationConstants.NormalizeStatus(statusRaw);
            if (normalizedStatus is null)
            {
                return ValidationError<PortalReconciliationRequestListResponse>(
                    "Trạng thái đề nghị không hợp lệ.",
                    new Dictionary<string, string[]> { ["status"] = ["Trạng thái đề nghị đối chiếu không hợp lệ."] });
            }
        }

        var items = await ListReconciliationRequestSummariesAsync(
            customerId, requestCode, receivableId, paymentSheetId, normalizedStatus, cancellationToken);

        return new(StatusCodes.Status200OK, Data: new PortalReconciliationRequestListResponse(items, items.Count));
    }

    public async Task<PortalOperationResult<PortalReconciliationRequestDetailDto>> GetReconciliationRequestDetailAsync(
        Guid customerId,
        Guid requestId,
        CancellationToken cancellationToken)
    {
        var dto = await LoadReconciliationDetailAsync(customerId, requestId, cancellationToken);
        if (dto is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.reconciliation_request_not_found",
                ErrorMessage: "Đề nghị đối chiếu công nợ không tồn tại hoặc không thuộc quyền truy cập của quý khách.");
        }

        return new(StatusCodes.Status200OK, Data: dto);
    }

    public async Task<PortalOperationResult<PortalReconciliationRequestDetailDto>> AddCustomerMessageAsync(
        Guid customerId,
        Guid customerAccountId,
        string? ipAddress,
        Guid requestId,
        string? idempotencyKeyRaw,
        AddCustomerReconciliationMessageInput input,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var idempotencyKey = idempotencyKeyRaw?.Trim();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            errors["idempotencyKey"] = ["Thiếu khóa chống gửi trùng (Idempotency-Key)."];
        }
        else if (idempotencyKey.Length > 128)
        {
            errors["idempotencyKey"] = ["Khóa chống gửi trùng tối đa 128 ký tự."];
        }

        var message = input.Message?.Trim();
        if (string.IsNullOrWhiteSpace(message))
        {
            errors["message"] = ["Vui lòng nhập nội dung trao đổi bổ sung."];
        }
        else if (message.Length > ReceivableReconciliationConstants.MaxExchangeMessageLength)
        {
            errors["message"] = [$"Nội dung trao đổi tối đa {ReceivableReconciliationConstants.MaxExchangeMessageLength} ký tự."];
        }

        var files = input.Files ?? [];
        ReceivableAttachmentValidator.ValidateFiles(files, errors);

        if (errors.Count > 0)
        {
            return ValidationError<PortalReconciliationRequestDetailDto>("Nội dung trao đổi không hợp lệ.", errors);
        }

        var filesFingerprint = await ReceivableAttachmentValidator.ComputeFilesFingerprintAsync(files, cancellationToken);
        var requestHash = ReceivableAttachmentValidator.ComputeSha256(
            $"{ReplyActionType}|{customerId:N}|{requestId:N}|{message}|{filesFingerprint}");

        var savedAttachments = new List<StoredAttachment>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(6006051)", cancellationToken);

            var existingKey = await db.Set<CustomerPortalIdempotencyKey>()
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    k => k.CustomerAccountId == customerAccountId && k.IdempotencyKey == idempotencyKey!,
                    cancellationToken);

            if (existingKey is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ResolveExistingIdempotency<PortalReconciliationRequestDetailDto>(
                    existingKey, ReplyActionType, requestHash);
            }

            var request = await db.Set<CustomerRequest>()
                .SingleOrDefaultAsync(
                    r => r.Id == requestId
                        && r.CustomerId == customerId
                        && r.RequestType == ReceivableReconciliationConstants.RequestType,
                    cancellationToken);

            if (request is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status404NotFound,
                    ErrorCode: "customer_portal.reconciliation_request_not_found",
                    ErrorMessage: "Đề nghị đối chiếu công nợ không tồn tại hoặc không thuộc quyền truy cập của quý khách.");
            }

            if (ReceivableReconciliationConstants.IsFinalStatus(request.Status))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(StatusCodes.Status409Conflict,
                    ErrorCode: "customer_portal.reconciliation_request_closed",
                    ErrorMessage: "Đề nghị đối chiếu đã hoàn tất xử lý; vui lòng gửi đề nghị mới nếu cần đối chiếu thêm.");
            }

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
                    UploadedById: customerAccountId,
                    UploadedAt: now,
                    Visibility: AttachmentVisibilities.Customer));
            }

            var authorName = await db.Set<CustomerAccount>()
                .AsNoTracking()
                .Where(a => a.Id == customerAccountId)
                .Select(a => a.ContactName)
                .SingleOrDefaultAsync(cancellationToken) ?? "Khách hàng";

            var exchanges = CustomerRequestExchanges.FromJson(request.Exchanges);
            exchanges.Add(new CustomerRequestExchangeItem(
                Id: Guid.NewGuid(),
                AuthorType: ReceivableReconciliationConstants.AuthorCustomer,
                AuthorId: customerAccountId,
                AuthorName: authorName,
                Message: message!,
                Attachments: savedAttachments,
                CreatedAt: now,
                Visibility: AttachmentVisibilities.Customer));

            request.Exchanges = CustomerRequestExchanges.ToJson(exchanges);
            request.UpdatedAt = now;

            if (request.AssignedTo is { } assignedUserId)
            {
                db.Add(new Notification
                {
                    Id = Guid.NewGuid(),
                    RecipientUserId = assignedUserId,
                    Title = $"Khách hàng bổ sung trao đổi cho {request.RequestCode}",
                    Message = $"Khách hàng đã gửi nội dung trao đổi/chứng từ mới cho đề nghị đối chiếu {request.RequestCode}.",
                    NotificationType = "ReceivableReconciliationCustomerReplied",
                    RelatedEntityType = nameof(CustomerRequest),
                    RelatedEntityId = request.Id,
                    CreatedAt = now,
                });
            }

            db.Add(new OutboxEvent
            {
                Id = Guid.NewGuid(),
                EventType = "ReceivableReconciliationCustomerReplied",
                Payload = JsonSerializer.Serialize(new
                {
                    requestId = request.Id,
                    requestCode = request.RequestCode,
                    customerId,
                    customerAccountId,
                    assignedTo = request.AssignedTo,
                    attachmentCount = savedAttachments.Count,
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
                Action = ReplyActionType,
                EntityType = nameof(CustomerRequest),
                EntityId = request.Id,
                EntityCode = request.RequestCode,
                StatusBefore = request.Status,
                StatusAfter = request.Status,
                IpAddress = ipAddress,
                ChangesJson = JsonSerializer.Serialize(new
                {
                    after = new
                    {
                        exchangeCount = exchanges.Count,
                        attachmentCount = savedAttachments.Count,
                    },
                }, CamelCaseJson),
                CreatedAt = now,
            });

            await db.SaveChangesAsync(cancellationToken);

            var detail = await LoadReconciliationDetailAsync(customerId, request.Id, cancellationToken);
            if (detail is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                DeleteFiles(savedAttachments);
                return new(StatusCodes.Status404NotFound,
                    ErrorCode: "customer_portal.reconciliation_request_not_found",
                    ErrorMessage: "Không tìm thấy đề nghị đối chiếu công nợ.");
            }

            db.Add(new CustomerPortalIdempotencyKey
            {
                Id = Guid.NewGuid(),
                CustomerAccountId = customerAccountId,
                IdempotencyKey = idempotencyKey!,
                ActionType = ReplyActionType,
                RequestHash = requestHash,
                StatusCode = StatusCodes.Status201Created,
                ResponseJson = JsonSerializer.Serialize(detail, CamelCaseJson),
                CreatedAt = now,
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new(StatusCodes.Status201Created, Data: detail);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            DeleteFiles(savedAttachments);
            throw;
        }
    }

    public async Task<PortalOperationResult<PortalAttachmentDownload>> OpenReconciliationAttachmentAsync(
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
                    && r.RequestType == ReceivableReconciliationConstants.RequestType,
                cancellationToken);

        if (request is null)
        {
            return AttachmentNotFound();
        }

        var allAttachments = StoredAttachments.FromJson(request.Attachments)
            .Concat(CustomerRequestExchanges.FromJson(request.Exchanges)
                .Where(CustomerRequestExchanges.IsCustomerVisible)
                .SelectMany(e => e.Attachments));

        var attachment = allAttachments.FirstOrDefault(
            a => a.Id == attachmentId && AttachmentVisibilities.IsCustomerVisible(a));

        if (attachment is null)
        {
            return AttachmentNotFound();
        }

        var stream = storage.OpenRead(attachment.StoragePath);
        if (stream is null)
        {
            return AttachmentNotFound();
        }

        return new(StatusCodes.Status200OK, Data: new PortalAttachmentDownload(
            stream,
            string.IsNullOrWhiteSpace(attachment.ContentType) ? "application/octet-stream" : attachment.ContentType,
            attachment.FileName));
    }

    private async Task<IReadOnlyList<PortalReconciliationRequestSummaryDto>> ListReconciliationRequestSummariesAsync(
        Guid customerId,
        string? requestCode,
        Guid? receivableId,
        Guid? paymentSheetId,
        string? status,
        CancellationToken cancellationToken)
    {
        var query = db.Set<CustomerRequest>()
            .AsNoTracking()
            .Where(r => r.CustomerId == customerId
                && r.RequestType == ReceivableReconciliationConstants.RequestType
                && r.RelatedEntityType == ReceivableReconciliationConstants.RelatedEntityType
                && r.RelatedEntityId.HasValue);

        if (!string.IsNullOrWhiteSpace(requestCode))
        {
            var term = requestCode.Trim();
            query = query.Where(r => EF.Functions.ILike(r.RequestCode, $"%{term}%"));
        }

        if (receivableId.HasValue)
        {
            query = query.Where(r => r.RelatedEntityId == receivableId.Value);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(r => r.Status == status);
        }

        var rows = await query
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0) return [];

        var targetReceivableIds = rows.Select(r => r.RelatedEntityId!.Value).Distinct().ToList();
        var receivableMeta = await (
            from r in db.Set<Receivable>().AsNoTracking()
            join ps in db.Set<PaymentSheet>().AsNoTracking() on r.PaymentSheetId equals ps.Id
            where r.CustomerId == customerId && targetReceivableIds.Contains(r.Id)
            select new { r.Id, r.PaymentSheetId, PaymentSheetCode = ps.Code })
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var assignedUserIds = rows.Where(r => r.AssignedTo.HasValue).Select(r => r.AssignedTo!.Value).Distinct().ToList();
        var userNames = assignedUserIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Set<User>().AsNoTracking()
                .Where(u => assignedUserIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);

        var result = new List<PortalReconciliationRequestSummaryDto>();
        foreach (var row in rows)
        {
            if (!receivableMeta.TryGetValue(row.RelatedEntityId!.Value, out var meta)) continue;
            if (paymentSheetId.HasValue && meta.PaymentSheetId != paymentSheetId.Value) continue;

            var visibleAttachmentsCount = StoredAttachments.FromJson(row.Attachments)
                .Count(AttachmentVisibilities.IsCustomerVisible);
            var visibleExchangesCount = CustomerRequestExchanges.FromJson(row.Exchanges)
                .Count(CustomerRequestExchanges.IsCustomerVisible);

            result.Add(new PortalReconciliationRequestSummaryDto(
                Id: row.Id,
                RequestCode: row.RequestCode,
                ReceivableId: meta.Id,
                PaymentSheetId: meta.PaymentSheetId,
                PaymentSheetCode: meta.PaymentSheetCode,
                PaymentRecordReference: row.PaymentRecordReference,
                Content: row.Content,
                Status: row.Status,
                AssignedToName: row.AssignedTo.HasValue ? userNames.GetValueOrDefault(row.AssignedTo.Value) : null,
                ResolutionResult: row.ResolutionResult,
                ResolvedAt: row.ResolvedAt,
                AttachmentCount: visibleAttachmentsCount,
                ExchangeCount: visibleExchangesCount,
                CreatedAt: row.CreatedAt,
                UpdatedAt: row.UpdatedAt));
        }

        return result;
    }

    private async Task<PortalReconciliationRequestDetailDto?> LoadReconciliationDetailAsync(
        Guid customerId,
        Guid requestId,
        CancellationToken cancellationToken)
    {
        var row = await db.Set<CustomerRequest>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                r => r.Id == requestId
                    && r.CustomerId == customerId
                    && r.RequestType == ReceivableReconciliationConstants.RequestType
                    && r.RelatedEntityType == ReceivableReconciliationConstants.RelatedEntityType
                    && r.RelatedEntityId.HasValue,
                cancellationToken);

        if (row is null) return null;

        var receivableInfo = await (
            from r in db.Set<Receivable>().AsNoTracking()
            join ps in db.Set<PaymentSheet>().AsNoTracking() on r.PaymentSheetId equals ps.Id
            join c in db.Set<Contract>().AsNoTracking() on ps.ContractId equals c.Id
            join p in db.Set<ProductionPeriod>().AsNoTracking() on ps.PeriodId equals p.Id
            where r.Id == row.RelatedEntityId!.Value && r.CustomerId == customerId
            select new
            {
                Receivable = r,
                PaymentSheetCode = ps.Code,
                ContractCode = c.Code,
                PeriodName = p.PeriodName,
            }).SingleOrDefaultAsync(cancellationToken);

        if (receivableInfo is null) return null;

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
            receivableInfo.Receivable.RemainingAmount,
            receivableInfo.Receivable.PaidAmount,
            receivableInfo.Receivable.DueDate,
            now);

        var attachments = StoredAttachments.FromJson(row.Attachments)
            .Where(AttachmentVisibilities.IsCustomerVisible)
            .Select(ToAttachmentDto)
            .ToList();

        var exchanges = CustomerRequestExchanges.FromJson(row.Exchanges)
            .Where(CustomerRequestExchanges.IsCustomerVisible)
            .OrderBy(e => e.CreatedAt)
            .Select(e => new PortalReconciliationExchangeDto(
                e.Id,
                e.AuthorType,
                e.AuthorName,
                e.Message,
                e.Attachments.Where(AttachmentVisibilities.IsCustomerVisible).Select(ToAttachmentDto).ToList(),
                e.CreatedAt))
            .ToList();

        return new PortalReconciliationRequestDetailDto(
            Id: row.Id,
            RequestCode: row.RequestCode,
            ReceivableId: receivableInfo.Receivable.Id,
            PaymentSheetId: receivableInfo.Receivable.PaymentSheetId,
            PaymentSheetCode: receivableInfo.PaymentSheetCode,
            ContractCode: receivableInfo.ContractCode,
            PeriodName: receivableInfo.PeriodName,
            TotalAmount: receivableInfo.Receivable.TotalAmount,
            PaidAmount: receivableInfo.Receivable.PaidAmount,
            RemainingAmount: receivableInfo.Receivable.RemainingAmount,
            DueDate: receivableInfo.Receivable.DueDate,
            ReceivableStatus: effectiveStatus,
            PaymentRecordReference: row.PaymentRecordReference,
            Content: row.Content,
            Status: row.Status,
            AssignedToName: row.AssignedTo.HasValue ? userNames.GetValueOrDefault(row.AssignedTo.Value) : null,
            ResolutionResult: row.ResolutionResult,
            ResolvedByName: row.ResolvedBy.HasValue ? userNames.GetValueOrDefault(row.ResolvedBy.Value) : null,
            ResolvedAt: row.ResolvedAt,
            Attachments: attachments,
            Exchanges: exchanges,
            CreatedAt: row.CreatedAt,
            UpdatedAt: row.UpdatedAt);
    }

    private async Task<(ResolvedReceivableTarget? Target, PortalOperationResult<PortalReconciliationRequestDetailDto>? Error)>
        ResolveCustomerReceivableAsync(
            Guid customerId,
            Guid? receivableId,
            Guid? paymentSheetId,
            string? paymentRecordReference,
            CancellationToken cancellationToken)
    {
        var query =
            from r in db.Set<Receivable>().AsNoTracking()
            join ps in db.Set<PaymentSheet>().AsNoTracking() on r.PaymentSheetId equals ps.Id
            join c in db.Set<Contract>().AsNoTracking() on ps.ContractId equals c.Id
            join p in db.Set<ProductionPeriod>().AsNoTracking() on ps.PeriodId equals p.Id
            where r.CustomerId == customerId
            select new
            {
                Receivable = r,
                PaymentSheetCode = ps.Code,
                PaymentSheetCreatedBy = ps.CreatedBy,
                ContractCode = c.Code,
                PeriodName = p.PeriodName,
            };

        if (receivableId.HasValue)
        {
            query = query.Where(x => x.Receivable.Id == receivableId.Value);
        }
        else if (paymentSheetId.HasValue)
        {
            query = query.Where(x => x.Receivable.PaymentSheetId == paymentSheetId.Value);
        }

        var row = await query.SingleOrDefaultAsync(cancellationToken);
        if (row is null
            || (paymentSheetId.HasValue && row.Receivable.PaymentSheetId != paymentSheetId.Value))
        {
            return (null, new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.receivable_not_found",
                ErrorMessage: "Khoản công nợ hoặc bảng thanh toán liên quan không tồn tại hoặc không thuộc quyền truy cập của quý khách."));
        }

        string? matchedRef = null;
        if (!string.IsNullOrWhiteSpace(paymentRecordReference))
        {
            var payments = ReceivablePaymentRecordParser.Parse(row.Receivable.PaymentRecords);
            var matched = ReceivablePaymentRecordParser.FindByReference(payments, paymentRecordReference);
            if (matched is null)
            {
                return (null, new(StatusCodes.Status404NotFound,
                    ErrorCode: "customer_portal.payment_record_not_found",
                    ErrorMessage: "Giao dịch thanh toán tham chiếu không khớp với khoản công nợ đã chọn."));
            }

            matchedRef = matched.ReferenceKey;
        }

        return (new ResolvedReceivableTarget(
            row.Receivable,
            row.PaymentSheetCode,
            row.PaymentSheetCreatedBy,
            row.ContractCode,
            row.PeriodName,
            matchedRef), null);
    }

    private async Task<AccountingRecipients> FindAccountingRecipientsAsync(
        Guid paymentSheetCreatedBy,
        CancellationToken cancellationToken)
    {
        var activeAccountants = await (
            from u in db.Set<User>().AsNoTracking()
            join r in db.Set<Role>().AsNoTracking() on u.RoleId equals r.Id
            where (u.Status == null || u.Status == "Active") && RoleCodes.KeToanRoles.Contains(r.Code)
            orderby u.FullName
            select new { u.Id, u.FullName }).ToListAsync(cancellationToken);

        var owner = await db.Set<User>().AsNoTracking()
            .Where(u => u.Id == paymentSheetCreatedBy && (u.Status == null || u.Status == "Active"))
            .Select(u => new { u.Id, u.FullName })
            .SingleOrDefaultAsync(cancellationToken);

        Guid? assignedId = owner?.Id ?? activeAccountants.FirstOrDefault()?.Id;
        string? assignedName = owner?.FullName ?? activeAccountants.FirstOrDefault()?.FullName;

        var recipients = activeAccountants.Select(a => a.Id).ToHashSet();
        if (assignedId.HasValue)
        {
            recipients.Add(assignedId.Value);
        }

        return new AccountingRecipients(assignedId, assignedName, [.. recipients]);
    }

    private static DateOnly? ParseOptionalDate(
        string? raw,
        string fieldName,
        string errorMessage,
        Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (DateOnly.TryParseExact(raw.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed;
        }

        errors[fieldName] = [errorMessage];
        return null;
    }

    private static PortalOperationResult<T> ResolveExistingIdempotency<T>(
        CustomerPortalIdempotencyKey existingKey,
        string expectedActionType,
        string requestHash)
    {
        if (!string.Equals(existingKey.ActionType, expectedActionType, StringComparison.Ordinal)
            || !string.Equals(existingKey.RequestHash, requestHash, StringComparison.Ordinal))
        {
            return new(StatusCodes.Status409Conflict,
                ErrorCode: "customer_portal.idempotency_conflict",
                ErrorMessage: "Khóa chống gửi trùng (Idempotency-Key) đã được sử dụng cho một nội dung hoặc tệp khác.");
        }

        return new(existingKey.StatusCode, RawJson: existingKey.ResponseJson);
    }

    private static PortalOperationResult<T> ValidationError<T>(
        string message,
        Dictionary<string, string[]> errors) =>
        new(StatusCodes.Status400BadRequest,
            ErrorCode: "customer_portal.validation_failed",
            ErrorMessage: message,
            Errors: errors);

    private static PortalOperationResult<PortalAttachmentDownload> AttachmentNotFound() =>
        new(StatusCodes.Status404NotFound,
            ErrorCode: "customer_portal.attachment_not_found",
            ErrorMessage: "Chứng từ không khả dụng hoặc bạn không có quyền xem.");

    private static PortalReceivableAttachmentDto ToAttachmentDto(StoredAttachment a) =>
        new(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt);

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
                // Best-effort cleanup on rollback
            }
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private sealed record ResolvedReceivableTarget(
        Receivable Receivable,
        string PaymentSheetCode,
        Guid PaymentSheetCreatedBy,
        string ContractCode,
        string PeriodName,
        string? MatchedPaymentReference);

    private sealed record AccountingRecipients(
        Guid? AssignedUserId,
        string? AssignedUserName,
        IReadOnlyList<Guid> RecipientUserIds);
}
