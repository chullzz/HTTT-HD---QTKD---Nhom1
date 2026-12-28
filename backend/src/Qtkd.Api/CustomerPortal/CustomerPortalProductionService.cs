using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.CustomerPortal;

public record PortalProductionAttachmentDto(
    Guid Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset UploadedAt);

public record PortalProductionServiceSummaryDto(
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string Unit,
    decimal TotalQuantity,
    int EntryCount);

public record PortalProductionFilterOptionContractDto(
    Guid Id,
    string Code,
    string Name);

public record PortalProductionFilterOptionServiceDto(
    Guid Id,
    string Code,
    string Name);

public record PortalProductionFilterOptionsDto(
    IReadOnlyList<PortalProductionFilterOptionContractDto> Contracts,
    IReadOnlyList<PortalProductionFilterOptionServiceDto> Services);

public record PortalProductionPeriodListItemDto(
    Guid PeriodId,
    Guid ContractId,
    string ContractCode,
    string ContractName,
    string PeriodName,
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    string ReconciliationStatus,
    DateTimeOffset? ReconciliationDueAt,
    bool IsLocked,
    string ConfirmationState,
    int StatementVersion,
    IReadOnlyList<PortalProductionServiceSummaryDto> ServiceSummaries);

public record PortalProductionPeriodListResponse(
    IReadOnlyList<PortalProductionPeriodListItemDto> Items,
    int TotalCount,
    PortalProductionFilterOptionsDto FilterOptions);

public record PortalProductionPeriodSummaryDto(
    Guid Id,
    Guid ContractId,
    string ContractCode,
    string ContractName,
    string PeriodName,
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    string ReconciliationStatus,
    DateTimeOffset? ReconciliationDueAt,
    bool IsLocked,
    string ConfirmationState,
    int StatementVersion,
    bool StatementDownloadable,
    IReadOnlyList<PortalProductionAttachmentDto> StatementAttachments);

public record PortalProductionVolumeItemDto(
    Guid Id,
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    DateTimeOffset OccurrenceDate,
    decimal Quantity,
    string Unit,
    string? DocumentNumber,
    DateTimeOffset? DocumentDate,
    IReadOnlyList<PortalProductionAttachmentDto> Attachments);

public record PortalProductionPeriodDetailDto(
    PortalProductionPeriodSummaryDto Period,
    IReadOnlyList<PortalProductionFilterOptionServiceDto> AvailableServices,
    IReadOnlyList<PortalProductionServiceSummaryDto> SummaryByService,
    IReadOnlyList<PortalProductionVolumeItemDto> Volumes);

/// <summary>
/// Cổng khách hàng: tra cứu, lọc và xem chi tiết Sản lượng dịch vụ theo kỳ (UC-58, PB-59, TASK-96).
/// Chỉ đọc, cô lập nghiêm ngặt theo <c>ICurrentCustomer.CustomerId</c> (ADR 0010) và lọc bỏ tệp nội bộ.
/// </summary>
public sealed class CustomerPortalProductionService(
    AppDbContext db,
    IAttachmentStorage storage)
{
    private static readonly ContractStatus[] VisibleContractStatuses =
    [
        ContractStatus.Approved,
        ContractStatus.Active,
        ContractStatus.Expired,
    ];

    public async Task<PortalProductionPeriodListResponse> ListAsync(
        Guid customerId,
        Guid? contractId,
        Guid? periodId,
        Guid? serviceId,
        string? reconciliationStatus,
        CancellationToken cancellationToken)
    {
        var allPeriods = await (
            from pp in db.Set<ProductionPeriod>().AsNoTracking()
            join c in db.Set<Contract>().AsNoTracking() on pp.ContractId equals c.Id
            where c.CustomerId == customerId
                && !c.IsAddendum
                && VisibleContractStatuses.Contains(c.Status)
                && db.Set<ProductionVolume>().Any(pv => pv.PeriodId == pp.Id)
            orderby pp.PeriodStart descending, pp.CreatedAt descending
            select new
            {
                pp.Id,
                pp.ContractId,
                ContractCode = c.Code,
                ContractName = c.Name,
                pp.PeriodName,
                pp.PeriodStart,
                pp.PeriodEnd,
                pp.ReconciliationStatus,
                pp.ReconciliationDueAt,
                pp.IsLocked,
                pp.StatementVersion,
                pp.CreatedAt,
            }).ToListAsync(cancellationToken);

        var contractOptions = allPeriods
            .GroupBy(x => x.ContractId)
            .Select(g =>
            {
                var first = g.First();
                return new PortalProductionFilterOptionContractDto(first.ContractId, first.ContractCode, first.ContractName);
            })
            .OrderBy(x => x.Code, StringComparer.Ordinal)
            .ToList();

        var customerPeriodIds = allPeriods.Select(x => x.Id).ToList();
        var groupedVolumeSummaries = customerPeriodIds.Count == 0
            ? []
            : await (
                from pv in db.Set<ProductionVolume>().AsNoTracking()
                join s in db.Set<Service>().AsNoTracking() on pv.ServiceId equals s.Id
                where customerPeriodIds.Contains(pv.PeriodId)
                group pv by new
                {
                    pv.PeriodId,
                    pv.ServiceId,
                    ServiceCode = s.Code,
                    ServiceName = s.Name,
                    pv.Unit,
                }
                into g
                select new
                {
                    g.Key.PeriodId,
                    g.Key.ServiceId,
                    g.Key.ServiceCode,
                    g.Key.ServiceName,
                    g.Key.Unit,
                    TotalQuantity = g.Sum(x => x.Quantity),
                    EntryCount = g.Count(),
                }).ToListAsync(cancellationToken);

        var serviceOptions = groupedVolumeSummaries
            .GroupBy(x => x.ServiceId)
            .Select(g =>
            {
                var first = g.First();
                return new PortalProductionFilterOptionServiceDto(first.ServiceId, first.ServiceCode, first.ServiceName);
            })
            .OrderBy(x => x.Code, StringComparer.Ordinal)
            .ToList();

        IEnumerable<Guid>? periodsContainingFilteredService = serviceId.HasValue
            ? groupedVolumeSummaries
                .Where(x => x.ServiceId == serviceId.Value)
                .Select(x => x.PeriodId)
                .ToHashSet()
            : null;

        var normalizedStatusFilter = string.IsNullOrWhiteSpace(reconciliationStatus)
            ? null
            : NormalizeReconciliationStatus(reconciliationStatus.Trim());

        var rows = allPeriods
            .Where(x => (!contractId.HasValue || x.ContractId == contractId.Value)
                && (!periodId.HasValue || x.Id == periodId.Value)
                && (periodsContainingFilteredService is null || periodsContainingFilteredService.Contains(x.Id))
                && (normalizedStatusFilter is null
                    || (normalizedStatusFilter == ReconciliationStatuses.Agreed
                        ? x.ReconciliationStatus == ReconciliationStatuses.Agreed || x.ReconciliationStatus == LegacyReconciledStatus
                        : x.ReconciliationStatus == normalizedStatusFilter)))
            .ToList();

        var matchedPeriodSet = rows.Select(x => x.Id).ToHashSet();
        var summaryLookup = groupedVolumeSummaries
            .Where(v => matchedPeriodSet.Contains(v.PeriodId) && (!serviceId.HasValue || v.ServiceId == serviceId.Value))
            .GroupBy(v => v.PeriodId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(v => new PortalProductionServiceSummaryDto(
                        v.ServiceId,
                        v.ServiceCode,
                        v.ServiceName,
                        v.Unit,
                        v.TotalQuantity,
                        v.EntryCount))
                    .OrderBy(x => x.ServiceCode, StringComparer.Ordinal)
                    .ToList());

        var items = rows.Select(x =>
        {
            var normalizedStatus = NormalizeReconciliationStatus(x.ReconciliationStatus);
            return new PortalProductionPeriodListItemDto(
                PeriodId: x.Id,
                ContractId: x.ContractId,
                ContractCode: x.ContractCode,
                ContractName: x.ContractName,
                PeriodName: x.PeriodName,
                PeriodStart: x.PeriodStart,
                PeriodEnd: x.PeriodEnd,
                ReconciliationStatus: normalizedStatus,
                ReconciliationDueAt: x.ReconciliationDueAt,
                IsLocked: x.IsLocked,
                ConfirmationState: MapConfirmationState(normalizedStatus),
                StatementVersion: x.StatementVersion,
                ServiceSummaries: summaryLookup.TryGetValue(x.Id, out var list) ? list : []);
        }).ToList();

        return new PortalProductionPeriodListResponse(
            Items: items,
            TotalCount: items.Count,
            FilterOptions: new PortalProductionFilterOptionsDto(contractOptions, serviceOptions));
    }

    public async Task<PortalOperationResult<PortalProductionPeriodDetailDto>> GetDetailAsync(
        Guid customerId,
        Guid periodId,
        Guid? serviceId,
        CancellationToken cancellationToken)
    {
        var row = await (
            from pp in db.Set<ProductionPeriod>().AsNoTracking()
            join c in db.Set<Contract>().AsNoTracking() on pp.ContractId equals c.Id
            where pp.Id == periodId
                && c.CustomerId == customerId
                && !c.IsAddendum
                && VisibleContractStatuses.Contains(c.Status)
            select new
            {
                Period = pp,
                ContractCode = c.Code,
                ContractName = c.Name,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.production_period_not_found",
                ErrorMessage: "Kỳ sản lượng không tồn tại hoặc không thuộc quyền truy cập.");
        }

        var volumeQuery =
            from pv in db.Set<ProductionVolume>().AsNoTracking()
            join s in db.Set<Service>().AsNoTracking() on pv.ServiceId equals s.Id
            where pv.PeriodId == periodId
            select new
            {
                Volume = pv,
                ServiceCode = s.Code,
                ServiceName = s.Name,
            };

        if (serviceId.HasValue)
        {
            volumeQuery = volumeQuery.Where(x => x.Volume.ServiceId == serviceId.Value);
        }

        var volumeRows = await volumeQuery
            .OrderBy(x => x.Volume.OccurrenceDate)
            .ThenBy(x => x.ServiceCode)
            .ToListAsync(cancellationToken);

        List<PortalProductionFilterOptionServiceDto> availableServices;
        if (!serviceId.HasValue)
        {
            availableServices = volumeRows
                .GroupBy(x => x.Volume.ServiceId)
                .Select(g =>
                {
                    var first = g.First();
                    return new PortalProductionFilterOptionServiceDto(first.Volume.ServiceId, first.ServiceCode, first.ServiceName);
                })
                .OrderBy(x => x.Code, StringComparer.Ordinal)
                .ToList();
        }
        else
        {
            var availableServiceRows = await (
                from pv in db.Set<ProductionVolume>().AsNoTracking()
                join s in db.Set<Service>().AsNoTracking() on pv.ServiceId equals s.Id
                where pv.PeriodId == periodId
                select new { s.Id, s.Code, s.Name })
                .Distinct()
                .OrderBy(x => x.Code)
                .ToListAsync(cancellationToken);

            availableServices = availableServiceRows
                .Select(x => new PortalProductionFilterOptionServiceDto(x.Id, x.Code, x.Name))
                .ToList();
        }

        var volumes = volumeRows.Select(x => new PortalProductionVolumeItemDto(
            Id: x.Volume.Id,
            ServiceId: x.Volume.ServiceId,
            ServiceCode: x.ServiceCode,
            ServiceName: x.ServiceName,
            OccurrenceDate: x.Volume.OccurrenceDate,
            Quantity: x.Volume.Quantity,
            Unit: x.Volume.Unit,
            DocumentNumber: x.Volume.DocumentNumber,
            DocumentDate: x.Volume.DocumentDate,
            Attachments: StoredAttachments.FromJson(x.Volume.Attachments)
                .Where(AttachmentVisibilities.IsCustomerVisible)
                .Select(ToAttachmentDto)
                .ToList())).ToList();

        var summaryByService = volumes
            .GroupBy(v => new { v.ServiceId, v.ServiceCode, v.ServiceName, v.Unit })
            .Select(g => new PortalProductionServiceSummaryDto(
                g.Key.ServiceId,
                g.Key.ServiceCode,
                g.Key.ServiceName,
                g.Key.Unit,
                g.Sum(x => x.Quantity),
                g.Count()))
            .OrderBy(x => x.ServiceCode)
            .ToList();

        var normalizedStatus = NormalizeReconciliationStatus(row.Period.ReconciliationStatus);
        var statementDownloadable = IsStatementDownloadable(normalizedStatus);
        var statementAttachments = statementDownloadable
            ? StoredAttachments.FromJson(row.Period.StatementAttachments)
                .Where(AttachmentVisibilities.IsCustomerVisible)
                .Select(ToAttachmentDto)
                .ToList()
            : [];

        var periodSummary = new PortalProductionPeriodSummaryDto(
            Id: row.Period.Id,
            ContractId: row.Period.ContractId,
            ContractCode: row.ContractCode,
            ContractName: row.ContractName,
            PeriodName: row.Period.PeriodName,
            PeriodStart: row.Period.PeriodStart,
            PeriodEnd: row.Period.PeriodEnd,
            ReconciliationStatus: normalizedStatus,
            ReconciliationDueAt: row.Period.ReconciliationDueAt,
            IsLocked: row.Period.IsLocked,
            ConfirmationState: MapConfirmationState(normalizedStatus),
            StatementVersion: row.Period.StatementVersion,
            StatementDownloadable: statementDownloadable,
            StatementAttachments: statementAttachments);

        return new(StatusCodes.Status200OK, Data: new PortalProductionPeriodDetailDto(
            Period: periodSummary,
            AvailableServices: availableServices,
            SummaryByService: summaryByService,
            Volumes: volumes));
    }

    public async Task<PortalOperationResult<PortalAttachmentDownload>> OpenVolumeAttachmentAsync(
        Guid customerId,
        Guid periodId,
        Guid volumeId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var attachmentsJson = await (
            from pv in db.Set<ProductionVolume>().AsNoTracking()
            join pp in db.Set<ProductionPeriod>().AsNoTracking() on pv.PeriodId equals pp.Id
            join c in db.Set<Contract>().AsNoTracking() on pp.ContractId equals c.Id
            where pv.Id == volumeId
                && pp.Id == periodId
                && c.CustomerId == customerId
                && !c.IsAddendum
                && VisibleContractStatuses.Contains(c.Status)
            select pv.Attachments)
            .SingleOrDefaultAsync(cancellationToken);

        if (attachmentsJson is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Chứng từ không khả dụng hoặc không thuộc phạm vi hiển thị.");
        }

        var attachment = StoredAttachments.FromJson(attachmentsJson)
            .Where(AttachmentVisibilities.IsCustomerVisible)
            .SingleOrDefault(a => a.Id == attachmentId);

        if (attachment is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.attachment_not_found",
                ErrorMessage: "Chứng từ không khả dụng hoặc không thuộc phạm vi hiển thị.");
        }

        var stream = storage.OpenRead(attachment.StoragePath);
        if (stream is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.attachment_missing",
                ErrorMessage: "Chứng từ không còn khả dụng.");
        }

        return new(StatusCodes.Status200OK, Data: new PortalAttachmentDownload(
            stream,
            string.IsNullOrWhiteSpace(attachment.ContentType) ? "application/octet-stream" : attachment.ContentType,
            attachment.FileName));
    }

    public async Task<PortalOperationResult<PortalAttachmentDownload>> OpenStatementAsync(
        Guid customerId,
        Guid periodId,
        Guid? attachmentId,
        string? format,
        CancellationToken cancellationToken)
    {
        var period = await (
            from pp in db.Set<ProductionPeriod>().AsNoTracking()
            join c in db.Set<Contract>().AsNoTracking() on pp.ContractId equals c.Id
            where pp.Id == periodId
                && c.CustomerId == customerId
                && !c.IsAddendum
                && VisibleContractStatuses.Contains(c.Status)
            select new
            {
                pp.ReconciliationStatus,
                pp.StatementAttachments,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (period is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.production_period_not_found",
                ErrorMessage: "Kỳ sản lượng không tồn tại hoặc không thuộc quyền truy cập.");
        }

        if (!IsStatementDownloadable(period.ReconciliationStatus))
        {
            return new(StatusCodes.Status409Conflict,
                ErrorCode: "customer_portal.statement_not_available",
                ErrorMessage: "Kỳ sản lượng chưa có bản kê đối soát hiệu lực hoặc đang được cập nhật.");
        }

        var visibleAttachments = StoredAttachments.FromJson(period.StatementAttachments)
            .Where(AttachmentVisibilities.IsCustomerVisible)
            .ToList();

        StoredAttachment? chosen = null;
        if (attachmentId.HasValue)
        {
            chosen = visibleAttachments.SingleOrDefault(a => a.Id == attachmentId.Value);
        }
        else if (!string.IsNullOrWhiteSpace(format))
        {
            var normalizedFormat = format.Trim().ToLowerInvariant();
            chosen = normalizedFormat switch
            {
                "pdf" => visibleAttachments.FirstOrDefault(a =>
                    a.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase)),
                "xlsx" or "excel" => visibleAttachments.FirstOrDefault(a =>
                    a.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)
                    || a.ContentType.Contains("spreadsheet", StringComparison.OrdinalIgnoreCase)),
                _ => null,
            };
        }
        else
        {
            chosen = visibleAttachments.FirstOrDefault(a =>
                a.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                ?? visibleAttachments.FirstOrDefault();
        }

        if (chosen is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.statement_not_found",
                ErrorMessage: "Không tìm thấy tệp bản kê sản lượng phù hợp.");
        }

        var stream = storage.OpenRead(chosen.StoragePath);
        if (stream is null)
        {
            return new(StatusCodes.Status404NotFound,
                ErrorCode: "customer_portal.statement_missing",
                ErrorMessage: "Bản kê không còn khả dụng.");
        }

        return new(StatusCodes.Status200OK, Data: new PortalAttachmentDownload(
            stream,
            string.IsNullOrWhiteSpace(chosen.ContentType) ? "application/octet-stream" : chosen.ContentType,
            chosen.FileName));
    }

    private const string LegacyReconciledStatus = "Reconciled";

    internal static string NormalizeReconciliationStatus(string reconciliationStatus) =>
        string.Equals(reconciliationStatus, LegacyReconciledStatus, StringComparison.Ordinal)
            ? ReconciliationStatuses.Agreed
            : reconciliationStatus;

    internal static string MapConfirmationState(string reconciliationStatus) =>
        NormalizeReconciliationStatus(reconciliationStatus) switch
        {
            ReconciliationStatuses.Agreed => "Confirmed",
            ReconciliationStatuses.PendingCustomerReconciliation => "PendingConfirmation",
            _ => "Updating",
        };

    private static bool IsStatementDownloadable(string reconciliationStatus) =>
        NormalizeReconciliationStatus(reconciliationStatus) is ReconciliationStatuses.PendingCustomerReconciliation or ReconciliationStatuses.Agreed;

    private static PortalProductionAttachmentDto ToAttachmentDto(StoredAttachment a) =>
        new(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt);
}
