using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.CustomerPortal;

public record PortalPaymentSheetLinkDto(
    Guid Id,
    string Code,
    string Status,
    bool IsAdjustment,
    string? AdjustmentKind);

public record PortalPaymentSheetLineDto(
    Guid Id,
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    Guid PriceListId,
    string PriceListCode,
    int PriceListVersion,
    string Unit,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    decimal TaxRate,
    decimal TaxAmount,
    decimal? PreviousQuantity,
    decimal? PreviousUnitPrice);

public record PortalPaymentSheetEsignSummaryDto(
    Guid SessionId,
    string Status,
    int? CurrentRoundOrder,
    string? CurrentRoundParty,
    string? CurrentRoundSignerName,
    bool CanCustomerSign);

public record PortalPaymentSheetAttachmentDto(
    Guid Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset UploadedAt,
    string Source);

public record PortalPaymentSheetListItemDto(
    Guid Id,
    string Code,
    Guid ContractId,
    string ContractCode,
    Guid PeriodId,
    string PeriodName,
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    bool IsAdjustment,
    string? AdjustmentKind,
    Guid? OriginalPaymentSheetId,
    decimal Subtotal,
    decimal TotalTax,
    decimal GrandTotal,
    string Status,
    string? ReconciliationStatus,
    string ApprovalStatus,
    string? EsignStatus,
    bool IsEffective);

public record PortalPaymentSheetListResponse(
    IReadOnlyList<PortalPaymentSheetListItemDto> Items,
    int TotalCount);

public record PortalPaymentSheetDetailDto(
    Guid Id,
    string Code,
    Guid ContractId,
    string ContractCode,
    string ContractName,
    Guid PeriodId,
    string PeriodName,
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    bool IsAdjustment,
    string? AdjustmentKind,
    string? AdjustmentReason,
    PortalPaymentSheetLinkDto? OriginalPaymentSheet,
    PortalPaymentSheetLinkDto? AdjustmentPaymentSheet,
    bool IsEffective,
    bool IsReadOnly,
    string Status,
    string? ReconciliationStatus,
    string ApprovalStatus,
    PortalPaymentSheetEsignSummaryDto? EsignSessionSummary,
    decimal Subtotal,
    decimal TotalTax,
    decimal GrandTotal,
    IReadOnlyList<PortalPaymentSheetLineDto> Lines,
    IReadOnlyList<PortalPaymentSheetAttachmentDto> Attachments,
    IReadOnlyList<string> AllowedActions);

/// <summary>
/// Cổng khách hàng: tra cứu danh sách và xem chi tiết Bảng thanh toán (UC-59, PB-60, PAY-03, PAY-05, ADR 0010, ADR 0018).
/// Toàn bộ dữ liệu Bảng thanh toán ở chế độ chỉ đọc, không cho sửa trực tiếp và lọc bỏ tuyệt đối tệp nội bộ.
/// </summary>
public sealed class CustomerPortalPaymentSheetsService(
    AppDbContext db,
    IAttachmentStorage storage,
    TimeProvider clock)
{
    private const string PaymentSheetDocumentType = "PaymentSheet";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static readonly string[] VisibleStatuses =
    [
        "WaitingCustomer",
        "CustomerDisputed",
        "CustomerAgreed",
        "Reconciled",
        "PendingApproval",
        "Approved",
        "Signing",
        "SigningComplete",
        "Published",
        "Expired",
    ];

    private static readonly string[] NonEffectiveVisibleStatuses =
    [
        "CustomerDisputed",
        "Expired",
    ];

    public async Task<PortalPaymentSheetListResponse> ListAsync(
        Guid customerId,
        Guid? contractId,
        Guid? periodId,
        string? status,
        CancellationToken cancellationToken)
    {
        var query =
            from ps in db.Set<PaymentSheet>().AsNoTracking()
            join c in db.Set<Contract>().AsNoTracking() on ps.ContractId equals c.Id
            join pp in db.Set<ProductionPeriod>().AsNoTracking() on ps.PeriodId equals pp.Id
            where ps.CustomerId == customerId
                && VisibleStatuses.Contains(ps.Status)
            select new
            {
                ps.Id,
                ps.Code,
                ps.ContractId,
                ContractCode = c.Code,
                ps.PeriodId,
                pp.PeriodName,
                pp.PeriodStart,
                pp.PeriodEnd,
                ps.IsAdjustment,
                ps.AdjustmentKind,
                ps.OriginalPaymentSheetId,
                ps.Subtotal,
                ps.TotalTax,
                ps.GrandTotal,
                ps.Status,
                ps.ReconciliationStatus,
                ps.CreatedAt,
            };

        if (contractId.HasValue)
        {
            query = query.Where(x => x.ContractId == contractId.Value);
        }

        if (periodId.HasValue)
        {
            query = query.Where(x => x.PeriodId == periodId.Value);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var trimmed = status.Trim();
            if (!VisibleStatuses.Contains(trimmed, StringComparer.Ordinal))
            {
                return new PortalPaymentSheetListResponse([], 0);
            }

            if (trimmed is "CustomerAgreed" or "Reconciled")
            {
                query = query.Where(x => x.Status == "CustomerAgreed" || x.Status == "Reconciled");
            }
            else if (trimmed == "Signing")
            {
                query = query.Where(x =>
                    x.Status == "Signing"
                    || (x.Status == "Approved"
                        && db.Set<EsignSession>()
                            .Where(s => s.DocumentType == PaymentSheetDocumentType && s.DocumentId == x.Id)
                            .OrderByDescending(s => s.CreatedAt)
                            .ThenByDescending(s => s.Id)
                            .Select(s => s.Status)
                            .FirstOrDefault() == EsignSessionStatuses.Signing));
            }
            else
            {
                query = query.Where(x => x.Status == trimmed);
            }
        }

        var rows = await query
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        var sheetIds = rows.Select(x => x.Id).ToList();
        var latestEsignBySheet = new Dictionary<Guid, string>();

        if (sheetIds.Count > 0)
        {
            var sessions = await db.Set<EsignSession>().AsNoTracking()
                .Where(s => s.DocumentType == PaymentSheetDocumentType && sheetIds.Contains(s.DocumentId))
                .OrderByDescending(s => s.CreatedAt)
                .ThenByDescending(s => s.Id)
                .Select(s => new { s.DocumentId, s.Status, s.CreatedAt })
                .ToListAsync(cancellationToken);

            foreach (var session in sessions)
            {
                latestEsignBySheet.TryAdd(session.DocumentId, session.Status);
            }
        }

        var items = rows.Select(x => new PortalPaymentSheetListItemDto(
            Id: x.Id,
            Code: x.Code,
            ContractId: x.ContractId,
            ContractCode: x.ContractCode,
            PeriodId: x.PeriodId,
            PeriodName: x.PeriodName,
            PeriodStart: x.PeriodStart,
            PeriodEnd: x.PeriodEnd,
            IsAdjustment: x.IsAdjustment,
            AdjustmentKind: x.AdjustmentKind,
            OriginalPaymentSheetId: x.OriginalPaymentSheetId,
            Subtotal: x.Subtotal,
            TotalTax: x.TotalTax,
            GrandTotal: x.GrandTotal,
            Status: x.Status,
            ReconciliationStatus: NormalizeReconciliationStatus(x.ReconciliationStatus, x.Status),
            ApprovalStatus: MapApprovalStatus(x.Status),
            EsignStatus: latestEsignBySheet.TryGetValue(x.Id, out var esignStatus) ? esignStatus : null,
            IsEffective: IsEffectiveStatus(x.Status))).ToList();

        return new PortalPaymentSheetListResponse(items, items.Count);
    }

    public async Task<PortalOperationResult<PortalPaymentSheetDetailDto>> GetDetailAsync(
        Guid customerId,
        Guid customerAccountId,
        string customerEmail,
        string? ipAddress,
        Guid id,
        CancellationToken cancellationToken)
    {
        var row = await (
            from ps in db.Set<PaymentSheet>().AsNoTracking()
            join c in db.Set<Contract>().AsNoTracking() on ps.ContractId equals c.Id
            join pp in db.Set<ProductionPeriod>().AsNoTracking() on ps.PeriodId equals pp.Id
            where ps.Id == id && ps.CustomerId == customerId
            select new
            {
                Sheet = ps,
                ContractCode = c.Code,
                ContractName = c.Name,
                pp.PeriodName,
                pp.PeriodStart,
                pp.PeriodEnd,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.payment_sheet_not_found",
                ErrorMessage: "Bảng thanh toán không tồn tại hoặc không thuộc quyền truy cập.");
        }

        if (!VisibleStatuses.Contains(row.Sheet.Status, StringComparer.Ordinal))
        {
            return new(StatusCodes.Status409Conflict,
                ErrorCode: "customer_portal.payment_sheet_unavailable",
                ErrorMessage: "Bảng thanh toán đang được cập nhật hoặc đã thu hồi.");
        }

        var lineRows = await LoadLinesAsync(db, id, cancellationToken);

        PortalPaymentSheetLinkDto? originalLink = null;
        if (row.Sheet.OriginalPaymentSheetId is { } originalId)
        {
            originalLink = await db.Set<PaymentSheet>().AsNoTracking()
                .Where(ps => ps.Id == originalId && ps.CustomerId == customerId && VisibleStatuses.Contains(ps.Status))
                .Select(ps => new PortalPaymentSheetLinkDto(ps.Id, ps.Code, ps.Status, ps.IsAdjustment, ps.AdjustmentKind))
                .SingleOrDefaultAsync(cancellationToken);
        }

        var adjustmentLink = await db.Set<PaymentSheet>().AsNoTracking()
            .Where(ps => ps.OriginalPaymentSheetId == id
                && ps.CustomerId == customerId
                && ps.IsAdjustment
                && VisibleStatuses.Contains(ps.Status))
            .OrderByDescending(ps => ps.CreatedAt)
            .ThenByDescending(ps => ps.Id)
            .Select(ps => new PortalPaymentSheetLinkDto(ps.Id, ps.Code, ps.Status, ps.IsAdjustment, ps.AdjustmentKind))
            .FirstOrDefaultAsync(cancellationToken);

        var latestSession = await db.Set<EsignSession>().AsNoTracking()
            .Where(s => s.DocumentType == PaymentSheetDocumentType && s.DocumentId == id)
            .OrderByDescending(s => s.CreatedAt)
            .ThenByDescending(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var esignSummary = BuildEsignSummary(latestSession, customerAccountId, customerEmail);
        var isEffective = IsEffectiveStatus(row.Sheet.Status);

        var attachments = new List<PortalPaymentSheetAttachmentDto>();
        if (isEffective)
        {
            attachments.AddRange(
                StoredAttachments.FromJson(row.Sheet.Attachments)
                    .Where(AttachmentVisibilities.IsCustomerVisible)
                    .Select(a => new PortalPaymentSheetAttachmentDto(
                        a.Id,
                        a.FileName,
                        a.ContentType,
                        a.SizeBytes,
                        a.UploadedAt,
                        Source: "Attachment")));

            if (IsDownloadableEsignSession(latestSession))
            {
                attachments.Add(new PortalPaymentSheetAttachmentDto(
                    Id: latestSession!.Id,
                    FileName: BuildEsignPdfFileName(row.Sheet.Code, latestSession.Status),
                    ContentType: "application/pdf",
                    SizeBytes: 0,
                    UploadedAt: latestSession.UpdatedAt ?? latestSession.CreatedAt,
                    Source: "EsignPdf"));
            }
        }

        var allowedActions = BuildAllowedActions(row.Sheet.Status, isEffective, esignSummary);

        // Ghi nhận lượt truy cập chỉ-thêm vào nhật ký (UC-59 bước 6), không sửa bảng thanh toán.
        db.Set<SystemAuditLog>().Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            CustomerAccountId = customerAccountId,
            Action = "ViewPaymentSheet",
            EntityType = nameof(PaymentSheet),
            EntityId = row.Sheet.Id,
            EntityCode = row.Sheet.Code,
            StatusAfter = row.Sheet.Status,
            IpAddress = ipAddress,
            CreatedAt = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);

        return new(StatusCodes.Status200OK, Data: new PortalPaymentSheetDetailDto(
            Id: row.Sheet.Id,
            Code: row.Sheet.Code,
            ContractId: row.Sheet.ContractId,
            ContractCode: row.ContractCode,
            ContractName: row.ContractName,
            PeriodId: row.Sheet.PeriodId,
            PeriodName: row.PeriodName,
            PeriodStart: row.PeriodStart,
            PeriodEnd: row.PeriodEnd,
            IsAdjustment: row.Sheet.IsAdjustment,
            AdjustmentKind: row.Sheet.AdjustmentKind,
            AdjustmentReason: row.Sheet.AdjustmentReason,
            OriginalPaymentSheet: originalLink,
            AdjustmentPaymentSheet: adjustmentLink,
            IsEffective: isEffective,
            IsReadOnly: true,
            Status: row.Sheet.Status,
            ReconciliationStatus: NormalizeReconciliationStatus(row.Sheet.ReconciliationStatus, row.Sheet.Status),
            ApprovalStatus: MapApprovalStatus(row.Sheet.Status),
            EsignSessionSummary: esignSummary,
            Subtotal: row.Sheet.Subtotal,
            TotalTax: row.Sheet.TotalTax,
            GrandTotal: row.Sheet.GrandTotal,
            Lines: lineRows,
            Attachments: attachments,
            AllowedActions: allowedActions));
    }

    /// <summary>Dòng thanh toán kèm đơn giá, thuế đã chốt; dùng chung với Hồ sơ chờ xử lý (UC-52).</summary>
    internal static Task<List<PortalPaymentSheetLineDto>> LoadLinesAsync(
        AppDbContext db,
        Guid paymentSheetId,
        CancellationToken cancellationToken) =>
        (
            from psl in db.Set<PaymentSheetLine>().AsNoTracking()
            join s in db.Set<Service>().AsNoTracking() on psl.ServiceId equals s.Id
            join pl in db.Set<PriceList>().AsNoTracking() on psl.PriceListId equals pl.Id
            where psl.PaymentSheetId == paymentSheetId
            orderby s.Code, pl.EffectiveFrom, pl.VersionNumber
            select new PortalPaymentSheetLineDto(
                psl.Id,
                psl.ServiceId,
                s.Code,
                s.Name,
                psl.PriceListId,
                pl.Code,
                pl.VersionNumber,
                psl.Unit,
                psl.Quantity,
                psl.UnitPrice,
                psl.LineTotal,
                psl.TaxRate,
                psl.TaxAmount,
                psl.PreviousQuantity,
                psl.PreviousUnitPrice))
            .ToListAsync(cancellationToken);

    public async Task<PortalOperationResult<PortalAttachmentDownload>> OpenAttachmentAsync(
        Guid customerId,
        Guid customerAccountId,
        string? ipAddress,
        Guid id,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var sheet = await db.Set<PaymentSheet>().AsNoTracking()
            .Where(ps => ps.Id == id && ps.CustomerId == customerId)
            .Select(ps => new { ps.Id, ps.Code, ps.Status, ps.Attachments })
            .SingleOrDefaultAsync(cancellationToken);

        if (sheet is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tài liệu không khả dụng.");
        }

        if (!VisibleStatuses.Contains(sheet.Status, StringComparer.Ordinal) || !IsEffectiveStatus(sheet.Status))
        {
            return new(StatusCodes.Status409Conflict,
                ErrorCode: "customer_portal.payment_sheet_not_effective",
                ErrorMessage: "Bản thanh toán không còn hiệu lực hoặc đang được cập nhật.");
        }

        string? storagePath = null;
        string? fileName = null;
        string? contentType = null;

        var matchedAttachment = StoredAttachments.FromJson(sheet.Attachments)
            .Where(AttachmentVisibilities.IsCustomerVisible)
            .SingleOrDefault(a => a.Id == attachmentId);

        if (matchedAttachment is not null)
        {
            storagePath = matchedAttachment.StoragePath;
            fileName = matchedAttachment.FileName;
            contentType = string.IsNullOrWhiteSpace(matchedAttachment.ContentType)
                ? "application/octet-stream"
                : matchedAttachment.ContentType;
        }
        else
        {
            var latestSession = await db.Set<EsignSession>().AsNoTracking()
                .Where(s => s.DocumentType == PaymentSheetDocumentType && s.DocumentId == id)
                .OrderByDescending(s => s.CreatedAt)
                .ThenByDescending(s => s.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (IsDownloadableEsignSession(latestSession) && latestSession!.Id == attachmentId)
            {
                storagePath = latestSession.PdfFilePath;
                fileName = BuildEsignPdfFileName(sheet.Code, latestSession.Status);
                contentType = "application/pdf";
            }
        }

        if (storagePath is null || fileName is null || contentType is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Tài liệu không khả dụng.");
        }

        var stream = storage.OpenRead(storagePath);
        if (stream is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.attachment_missing",
                ErrorMessage: "Tài liệu không còn khả dụng.");
        }

        try
        {
            db.Set<SystemAuditLog>().Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                CustomerAccountId = customerAccountId,
                Action = "DownloadPaymentSheetAttachment",
                EntityType = nameof(PaymentSheet),
                EntityId = sheet.Id,
                EntityCode = sheet.Code,
                StatusAfter = sheet.Status,
                ChangesJson = JsonSerializer.Serialize(new { attachmentId, fileName }),
                IpAddress = ipAddress,
                CreatedAt = clock.GetUtcNow(),
            });
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }

        return new(StatusCodes.Status200OK, Data: new PortalAttachmentDownload(
            stream,
            contentType,
            fileName));
    }

    private static bool IsDownloadableEsignSession(EsignSession? session) =>
        session is not null
        && !string.IsNullOrWhiteSpace(session.PdfFilePath)
        && session.Status is EsignSessionStatuses.Signing or EsignSessionStatuses.Signed;

    private static string BuildEsignPdfFileName(string sheetCode, string sessionStatus) =>
        string.Equals(sessionStatus, EsignSessionStatuses.Signed, StringComparison.Ordinal)
            ? $"{sheetCode}-da-ky-dien-tu.pdf"
            : $"{sheetCode}-ky-dien-tu.pdf";

    internal static string? NormalizeReconciliationStatus(string? reconciliationStatus, string sheetStatus)
    {
        if (!string.IsNullOrWhiteSpace(reconciliationStatus))
        {
            return reconciliationStatus.Trim() switch
            {
                ReconciliationStatuses.Agreed or "CustomerAgreed" => "CustomerAgreed",
                ReconciliationStatuses.Disputed or "CustomerDisputed" => "CustomerDisputed",
                "WaitingCustomer" or ReconciliationStatuses.PendingCustomerReconciliation => "WaitingCustomer",
                var other => other,
            };
        }

        return sheetStatus switch
        {
            "WaitingCustomer" => "WaitingCustomer",
            "CustomerDisputed" => "CustomerDisputed",
            "CustomerAgreed" or "Reconciled" or "PendingApproval" or "Approved" or "Signing" or "SigningComplete" or "Published" or "Expired" => "CustomerAgreed",
            _ => null,
        };
    }

    internal static string MapApprovalStatus(string sheetStatus) =>
        sheetStatus switch
        {
            "WaitingCustomer" or "CustomerAgreed" or "CustomerDisputed" or "Reconciled" => "NotSubmitted",
            "PendingApproval" => "PendingApproval",
            "Approved" or "Signing" => "Approved",
            "SigningComplete" => "SigningComplete",
            "Published" => "Published",
            "Expired" => "Expired",
            _ => sheetStatus,
        };

    private static bool IsEffectiveStatus(string sheetStatus) =>
        !NonEffectiveVisibleStatuses.Contains(sheetStatus, StringComparer.Ordinal);

    private static PortalPaymentSheetEsignSummaryDto? BuildEsignSummary(
        EsignSession? session,
        Guid customerAccountId,
        string customerEmail)
    {
        if (session is null)
            return null;

        List<EsignSignRoundItem> rounds = [];
        try
        {
            rounds = JsonSerializer.Deserialize<List<EsignSignRoundItem>>(session.SignRounds, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            rounds = [];
        }

        var currentRound = rounds
            .OrderBy(r => r.Order)
            .FirstOrDefault(r => string.Equals(r.Status, EsignSignRoundStatuses.InProgress, StringComparison.OrdinalIgnoreCase));

        var normalizedCustomerEmail = customerEmail?.Trim();
        var canCustomerSign = string.Equals(session.Status, EsignSessionStatuses.Signing, StringComparison.Ordinal)
            && currentRound is not null
            && string.Equals(currentRound.Party, EsignSignerParties.Customer, StringComparison.OrdinalIgnoreCase)
            && (currentRound.SignerUserId == customerAccountId
                || (!string.IsNullOrWhiteSpace(normalizedCustomerEmail)
                    && string.Equals(currentRound.SignerEmail?.Trim(), normalizedCustomerEmail, StringComparison.OrdinalIgnoreCase)));

        return new PortalPaymentSheetEsignSummaryDto(
            SessionId: session.Id,
            Status: session.Status,
            CurrentRoundOrder: currentRound?.Order,
            CurrentRoundParty: currentRound?.Party,
            CurrentRoundSignerName: currentRound?.SignerName,
            CanCustomerSign: canCustomerSign);
    }

    private static List<string> BuildAllowedActions(
        string sheetStatus,
        bool isEffective,
        PortalPaymentSheetEsignSummaryDto? esignSummary)
    {
        var actions = new List<string>();
        if (!isEffective)
            return actions;

        if (esignSummary?.CanCustomerSign == true && sheetStatus is "Approved" or "Signing")
        {
            actions.Add("Sign");
            actions.Add("DeclineSign");
        }

        if (sheetStatus is "Approved" or "Signing" or "SigningComplete" or "Published")
        {
            actions.Add("RequestAdjustment");
        }

        return actions;
    }
}
