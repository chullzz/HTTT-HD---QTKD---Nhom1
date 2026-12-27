using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;
using Qtkd.Api.System;

namespace Qtkd.Api.Billing;

public sealed class PaymentSheetCalculationResult
{
    public PaymentSheetPreviewResponse? Preview { get; init; }
    public int StatusCode { get; init; } = StatusCodes.Status200OK;
    public string? ErrorTitle { get; init; }
    public Guid? ExistingPaymentSheetId { get; init; }
    public string? ExistingPaymentSheetCode { get; init; }
    public IReadOnlyList<MissingServicePriceItem>? MissingPrices { get; init; }
    public bool Succeeded => Preview is not null;
}

/// <summary>
/// Động cơ tự lập Bảng thanh toán từ Hợp đồng, các Bảng giá phù hợp theo ngày phát sinh
/// và Sản lượng của Kỳ sản lượng đã khóa/đã đối soát (UC-38, PB-40, PAY-01, PAY-02, PAY-03, ADR 0018).
/// </summary>
public sealed class PaymentSheetOperations(AppDbContext db, TimeProvider clock)
{
    private static readonly string[] EligibleHistoricalPriceListStatuses = ["Active", "Superseded", "Expired"];

    public async Task<IReadOnlyList<PaymentSheetListItem>> ListAsync(CancellationToken ct)
    {
        var rows = await (
            from ps in db.Set<PaymentSheet>().AsNoTracking()
            join c in db.Set<Customer>().AsNoTracking() on ps.CustomerId equals c.Id
            join ctItem in db.Set<Contract>().AsNoTracking() on ps.ContractId equals ctItem.Id
            join p in db.Set<ProductionPeriod>().AsNoTracking() on ps.PeriodId equals p.Id
            join u in db.Set<User>().AsNoTracking() on ps.CreatedBy equals u.Id into users
            from u in users.DefaultIfEmpty()
            orderby ps.CreatedAt descending, ps.Code descending
            select new
            {
                ps.Id,
                ps.Code,
                ps.CustomerId,
                CustomerCode = c.Code,
                CustomerName = c.Name,
                ps.ContractId,
                ContractCode = ctItem.Code,
                ps.PeriodId,
                p.PeriodName,
                ps.Status,
                ps.ReconciliationStatus,
                ps.Subtotal,
                ps.TotalTax,
                ps.GrandTotal,
                ps.CreatedBy,
                CreatedByName = u != null ? u.FullName : null,
                ps.CreatedAt,
            }).ToListAsync(ct);

        if (rows.Count == 0)
        {
            return [];
        }

        var sheetIds = rows.Select(r => r.Id).ToList();
        var lineCounts = await db.Set<PaymentSheetLine>().AsNoTracking()
            .Where(l => sheetIds.Contains(l.PaymentSheetId))
            .GroupBy(l => l.PaymentSheetId)
            .Select(g => new { PaymentSheetId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PaymentSheetId, x => x.Count, ct);

        return rows.Select(r => new PaymentSheetListItem(
            r.Id,
            r.Code,
            r.CustomerId,
            r.CustomerCode,
            r.CustomerName,
            r.ContractId,
            r.ContractCode,
            r.PeriodId,
            r.PeriodName,
            r.Status,
            r.ReconciliationStatus,
            r.Subtotal,
            r.TotalTax,
            r.GrandTotal,
            lineCounts.GetValueOrDefault(r.Id),
            r.CreatedBy,
            r.CreatedByName,
            r.CreatedAt)).ToList();
    }

    public async Task<PaymentSheetDetail?> DetailAsync(Guid id, CancellationToken ct)
    {
        var header = await (
            from ps in db.Set<PaymentSheet>().AsNoTracking()
            join c in db.Set<Customer>().AsNoTracking() on ps.CustomerId equals c.Id
            join ctItem in db.Set<Contract>().AsNoTracking() on ps.ContractId equals ctItem.Id
            join p in db.Set<ProductionPeriod>().AsNoTracking() on ps.PeriodId equals p.Id
            join u in db.Set<User>().AsNoTracking() on ps.CreatedBy equals u.Id into users
            from u in users.DefaultIfEmpty()
            where ps.Id == id
            select new
            {
                ps.Id,
                ps.Code,
                ps.CustomerId,
                CustomerCode = c.Code,
                CustomerName = c.Name,
                ps.ContractId,
                ContractCode = ctItem.Code,
                ContractName = ctItem.Name,
                ctItem.PaymentTerms,
                ps.PeriodId,
                p.PeriodName,
                p.PeriodStart,
                p.PeriodEnd,
                ps.Status,
                ps.ReconciliationStatus,
                ps.IsAdjustment,
                ps.AdjustmentKind,
                ps.AdjustmentReason,
                ps.EditReason,
                ps.Attachments,
                ps.OriginalPaymentSheetId,
                ps.Subtotal,
                ps.TotalTax,
                ps.GrandTotal,
                ps.Version,
                ps.CreatedBy,
                CreatedByName = u != null ? u.FullName : null,
                ps.CreatedAt,
                ps.UpdatedAt,
            }).SingleOrDefaultAsync(ct);

        if (header is null) return null;

        var lines = await (
            from l in db.Set<PaymentSheetLine>().AsNoTracking()
            join s in db.Set<Service>().AsNoTracking() on l.ServiceId equals s.Id
            join pl in db.Set<PriceList>().AsNoTracking() on l.PriceListId equals pl.Id
            where l.PaymentSheetId == id
            orderby s.Code, pl.EffectiveFrom, pl.VersionNumber
            select new PaymentSheetLineItem(
                l.Id,
                l.ServiceId,
                s.Code,
                s.Name,
                l.PriceListId,
                pl.Code,
                pl.VersionNumber,
                l.Unit,
                l.Quantity,
                l.UnitPrice,
                l.LineTotal,
                l.TaxRate,
                l.TaxAmount,
                l.PreviousQuantity,
                l.PreviousUnitPrice)).ToListAsync(ct);

        var approvalInstanceId = await db.Set<ApprovalInstance>().AsNoTracking()
            .Where(i => i.DocumentType == ApprovalSeed.PaymentSheetDocumentType && i.DocumentId == id)
            .OrderByDescending(i => i.SubmittedAtUtc)
            .Select(i => (Guid?)i.Id)
            .FirstOrDefaultAsync(ct);

        var originalCode = header.OriginalPaymentSheetId is null
            ? null
            : await db.Set<PaymentSheet>().Where(s => s.Id == header.OriginalPaymentSheetId).Select(s => s.Code).SingleAsync(ct);
        var adjustments = await db.Set<PaymentSheet>().AsNoTracking()
            .Where(s => s.OriginalPaymentSheetId == id)
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new PaymentSheetRelatedAdjustment(
                s.Id, s.Code, s.AdjustmentKind, s.AdjustmentReason, s.Status, s.CreatedAt))
            .ToListAsync(ct);

        var session = await db.Set<EsignSession>().AsNoTracking()
            .Where(s => s.DocumentType == PaymentSheetSigningDocumentHandler.DocumentTypeCode && s.DocumentId == id)
            .OrderByDescending(s => s.CreatedAt)
            .ThenByDescending(s => s.Id)
            .FirstOrDefaultAsync(ct);
        var receivable = await db.Set<Receivable>().AsNoTracking().SingleOrDefaultAsync(r => r.PaymentSheetId == id, ct);

        var customerFeedbacks = await CustomerFeedbackRequests(id)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(ct);

        return new PaymentSheetDetail(
            header.Id,
            header.Code,
            header.CustomerId,
            header.CustomerCode,
            header.CustomerName,
            header.ContractId,
            header.ContractCode,
            header.ContractName,
            header.PeriodId,
            header.PeriodName,
            header.PeriodStart,
            header.PeriodEnd,
            header.Status,
            header.ReconciliationStatus,
            header.IsAdjustment,
            header.Subtotal,
            header.TotalTax,
            header.GrandTotal,
            header.Version,
            header.CreatedBy,
            header.CreatedByName,
            header.CreatedAt,
            header.UpdatedAt,
            lines,
            approvalInstanceId,
            header.AdjustmentKind,
            header.AdjustmentReason,
            header.OriginalPaymentSheetId,
            originalCode,
            adjustments,
            header.PaymentTerms,
            session is null ? null : ToSigningOutcome(session),
            receivable is null ? null : PaymentSheetReceivable.From(receivable, clock.GetUtcNow()),
            header.EditReason,
            StoredAttachments.FromJson(header.Attachments)
                .Select(a => new PaymentSheetAttachmentItem(a.Id, a.FileName, a.SizeBytes))
                .ToList(),
            customerFeedbacks.Select(ToCustomerFeedback).ToList());
    }

    /// <summary>Tệp minh chứng Khách hàng gửi kèm phản hồi về Bảng thanh toán; <c>null</c> khi không có.</summary>
    public async Task<StoredAttachment?> FindCustomerFeedbackAttachmentAsync(Guid sheetId, Guid attachmentId, CancellationToken ct)
    {
        var attachments = await CustomerFeedbackRequests(sheetId).Select(r => r.Attachments).ToListAsync(ct);
        return attachments.SelectMany(StoredAttachments.FromJson).SingleOrDefault(a => a.Id == attachmentId);
    }

    private IQueryable<CustomerRequest> CustomerFeedbackRequests(Guid sheetId) =>
        db.Set<CustomerRequest>().AsNoTracking()
            .Where(r => r.RequestType == CustomerPortalDocumentService.DocumentFeedbackRequestType
                && r.RelatedEntityType == PortalDocumentTypes.PaymentSheet
                && r.RelatedEntityId == sheetId);

    private static PaymentSheetCustomerFeedback ToCustomerFeedback(CustomerRequest request)
    {
        var (feedbackType, targetSection) = PortalFeedbackTypes.ParseReason(request.Reason);
        return new PaymentSheetCustomerFeedback(
            request.Id,
            request.RequestCode,
            PortalFeedbackTypes.Labels.GetValueOrDefault(feedbackType, feedbackType),
            targetSection,
            request.Content,
            request.CreatedAt,
            [.. StoredAttachments.FromJson(request.Attachments).Select(a => new PaymentSheetAttachmentItem(a.Id, a.FileName, a.SizeBytes))]);
    }

    private static PaymentSheetSigningOutcome ToSigningOutcome(EsignSession session) => new(
        session.Id,
        session.Status,
        ContractSigningService.ToSummary(session).Rounds
            .Select(r => new PaymentSheetSigningRound(r.Order, r.Party, r.SignerName, r.Status, r.SignedAt))
            .ToList());

    public async Task<PaymentSheetLookupsResponse> LookupsAsync(CancellationToken ct)
    {
        var customers = await db.Set<Customer>().AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new PaymentSheetLookupCustomer(c.Id, c.Code, c.Name))
            .ToListAsync(ct);

        var contracts = await db.Set<Contract>().AsNoTracking()
            .Where(c => !c.IsAddendum)
            .OrderBy(c => c.Code)
            .Select(c => new PaymentSheetLookupContract(
                c.Id,
                c.Code,
                c.Name,
                c.CustomerId,
                c.Status.ToString(),
                c.EffectiveDate,
                c.ExpiryDate))
            .ToListAsync(ct);

        var existingOriginalSheets = await db.Set<PaymentSheet>().AsNoTracking()
            .Where(ps => !ps.IsAdjustment)
            .Select(ps => new { ps.PeriodId, ps.Id, ps.Code })
            .ToDictionaryAsync(x => x.PeriodId, x => (x.Id, x.Code), ct);

        var rawPeriods = await db.Set<ProductionPeriod>().AsNoTracking()
            .OrderByDescending(p => p.PeriodStart)
            .ThenBy(p => p.PeriodName)
            .Select(p => new
            {
                p.Id,
                p.ContractId,
                p.PeriodName,
                p.PeriodStart,
                p.PeriodEnd,
                p.IsLocked,
                p.ReconciliationStatus,
            })
            .ToListAsync(ct);

        var periods = rawPeriods.Select(p =>
        {
            var hasExisting = existingOriginalSheets.TryGetValue(p.Id, out var sheet);
            return new PaymentSheetLookupPeriod(
                p.Id,
                p.ContractId,
                p.PeriodName,
                p.PeriodStart,
                p.PeriodEnd,
                p.IsLocked,
                p.ReconciliationStatus,
                hasExisting ? sheet.Id : null,
                hasExisting ? sheet.Code : null);
        }).ToList();

        return new PaymentSheetLookupsResponse(customers, contracts, periods);
    }

    public async Task<PaymentSheetCalculationResult> ComputePreviewAsync(
        PaymentSheetCalculationRequest request,
        CancellationToken ct)
    {
        if (request.CustomerId == Guid.Empty || request.ContractId == Guid.Empty || request.PeriodId == Guid.Empty)
        {
            return new PaymentSheetCalculationResult
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ErrorTitle = "Vui lòng chọn đầy đủ Khách hàng, Hợp đồng và Kỳ sản lượng.",
            };
        }

        var customer = await db.Set<Customer>().AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == request.CustomerId, ct);
        if (customer is null)
        {
            return new PaymentSheetCalculationResult
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ErrorTitle = "Không tìm thấy Khách hàng đã chọn.",
            };
        }

        var contract = await db.Set<Contract>().AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == request.ContractId && !c.IsAddendum, ct);
        if (contract is null || contract.CustomerId != customer.Id)
        {
            return new PaymentSheetCalculationResult
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ErrorTitle = "Hợp đồng không tồn tại hoặc không thuộc Khách hàng đã chọn.",
            };
        }

        var period = await db.Set<ProductionPeriod>().AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == request.PeriodId, ct);
        if (period is null || period.ContractId != contract.Id)
        {
            return new PaymentSheetCalculationResult
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ErrorTitle = "Kỳ sản lượng không tồn tại hoặc không thuộc Hợp đồng đã chọn.",
            };
        }

        // UC-38 A2d: mỗi Kỳ sản lượng chỉ có tối đa một Bảng thanh toán gốc (!IsAdjustment).
        var existingSheet = await db.Set<PaymentSheet>().AsNoTracking()
            .Where(ps => ps.PeriodId == period.Id && !ps.IsAdjustment)
            .Select(ps => new { ps.Id, ps.Code })
            .FirstOrDefaultAsync(ct);
        if (existingSheet is not null)
        {
            return new PaymentSheetCalculationResult
            {
                StatusCode = StatusCodes.Status409Conflict,
                ErrorTitle = $"Kỳ sản lượng \"{period.PeriodName}\" đã có Bảng thanh toán ({existingSheet.Code}).",
                ExistingPaymentSheetId = existingSheet.Id,
                ExistingPaymentSheetCode = existingSheet.Code,
            };
        }

        // PAY-01, UC-38 A2a: Hợp đồng gốc phải đang ở trạng thái Hiệu lực (Active).
        if (contract.Status != ContractStatus.Active)
        {
            return new PaymentSheetCalculationResult
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ErrorTitle = "Hợp đồng không ở trạng thái Hiệu lực (đã hết hạn, đã hủy hoặc chưa có hiệu lực) nên không thể lập Bảng thanh toán.",
            };
        }

        // PAY-02, UC-38 A2c: Kỳ sản lượng phải đã khóa kỳ và được Khách hàng đồng ý (Agreed).
        if (!period.IsLocked || !string.Equals(period.ReconciliationStatus, "Agreed", StringComparison.Ordinal))
        {
            return new PaymentSheetCalculationResult
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ErrorTitle = !period.IsLocked
                    ? "Kỳ sản lượng chưa được khóa kỳ. Vui lòng hoàn tất đối soát và khóa kỳ trước khi lập Bảng thanh toán."
                    : "Kỳ sản lượng chưa được Khách hàng đồng ý đối soát. Vui lòng hoàn tất đối soát lại trước khi lập Bảng thanh toán.",
            };
        }

        var volumes = await db.Set<ProductionVolume>().AsNoTracking()
            .Where(v => v.PeriodId == period.Id)
            .OrderBy(v => v.OccurrenceDate)
            .ThenBy(v => v.Id)
            .ToListAsync(ct);

        if (volumes.Count == 0)
        {
            return new PaymentSheetCalculationResult
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ErrorTitle = "Kỳ sản lượng không có dữ liệu sản lượng để lập Bảng thanh toán.",
            };
        }

        var serviceIds = volumes.Select(v => v.ServiceId).Distinct().ToList();
        var servicesById = await (
            from s in db.Set<Service>().AsNoTracking()
            join t in db.Set<TaxRate>().AsNoTracking() on s.TaxRateId equals t.Id
            where serviceIds.Contains(s.Id)
            select new { s.Id, s.Code, s.Name, TaxRate = t.Rate })
            .ToDictionaryAsync(x => x.Id, ct);

        var todayUtc = UtcDay(clock.GetUtcNow());

        // ADR 0018, PAY-01: Bảng giá đã qua phê duyệt của Hợp đồng (Active, Superseded, Expired, hoặc Approved đã tới EffectiveFrom).
        var contractPriceLists = await db.Set<PriceList>().AsNoTracking()
            .Where(pl => pl.ContractId == contract.Id
                && (EligibleHistoricalPriceListStatuses.Contains(pl.Status) || pl.Status == "Approved"))
            .ToListAsync(ct);

        var eligiblePriceLists = contractPriceLists
            .Where(pl => EligibleHistoricalPriceListStatuses.Contains(pl.Status)
                || (pl.Status == "Approved" && UtcDay(pl.EffectiveFrom) <= todayUtc))
            .ToList();

        var eligiblePriceListIds = eligiblePriceLists.Select(pl => pl.Id).ToList();
        var priceLinesByPriceList = await db.Set<PriceListLine>().AsNoTracking()
            .Where(l => eligiblePriceListIds.Contains(l.PriceListId) && serviceIds.Contains(l.ServiceId))
            .ToListAsync(ct);

        var priceLineLookup = priceLinesByPriceList
            .ToDictionary(l => (l.PriceListId, l.ServiceId));

        var missing = new Dictionary<(Guid ServiceId, DateOnly Day), MissingServicePriceItem>();
        var grouped = new Dictionary<(Guid ServiceId, Guid PriceListId), GroupedBucket>();

        foreach (var volume in volumes)
        {
            var occDay = UtcDay(volume.OccurrenceDate);
            var matchedPriceList = eligiblePriceLists
                .Where(pl => priceLineLookup.ContainsKey((pl.Id, volume.ServiceId))
                    && UtcDay(pl.EffectiveFrom) <= occDay
                    && (pl.EffectiveTo is null || occDay <= UtcDay(pl.EffectiveTo.Value)))
                .OrderByDescending(pl => UtcDay(pl.EffectiveFrom))
                .ThenByDescending(pl => pl.VersionNumber)
                .ThenByDescending(pl => pl.CreatedAt)
                .FirstOrDefault();

            if (matchedPriceList is null)
            {
                var key = (volume.ServiceId, occDay);
                if (!missing.ContainsKey(key))
                {
                    var svc = servicesById.GetValueOrDefault(volume.ServiceId);
                    missing[key] = new MissingServicePriceItem(
                        volume.ServiceId,
                        svc?.Code ?? volume.ServiceId.ToString(),
                        svc?.Name ?? "Dịch vụ không xác định",
                        occDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                }
                continue;
            }

            var priceLine = priceLineLookup[(matchedPriceList.Id, volume.ServiceId)];
            var groupKey = (volume.ServiceId, matchedPriceList.Id);
            if (!grouped.TryGetValue(groupKey, out var bucket))
            {
                bucket = new GroupedBucket(matchedPriceList, priceLine);
                grouped[groupKey] = bucket;
            }

            bucket.Quantity += volume.Quantity;
        }

        // UC-38 A2b, PAY-01: từ chối nếu bất kỳ bản ghi sản lượng nào thiếu Bảng giá phù hợp tại ngày phát sinh.
        if (missing.Count > 0)
        {
            var missingList = missing.Values
                .OrderBy(m => m.ServiceCode, StringComparer.Ordinal)
                .ThenBy(m => m.OccurrenceDate, StringComparer.Ordinal)
                .ToList();
            var summary = string.Join("; ", missingList.Select(m => $"{m.ServiceName} ({m.OccurrenceDate})"));
            return new PaymentSheetCalculationResult
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ErrorTitle = $"Thiếu bảng giá phù hợp cho dịch vụ: {summary}.",
                MissingPrices = missingList,
            };
        }

        var lineItems = new List<PaymentSheetLineItem>(grouped.Count);
        decimal subtotal = 0m;
        decimal totalTax = 0m;

        foreach (var ((serviceId, priceListId), bucket) in grouped
            .OrderBy(kv => servicesById[kv.Key.ServiceId].Code, StringComparer.Ordinal)
            .ThenBy(kv => kv.Value.PriceList.EffectiveFrom)
            .ThenBy(kv => kv.Value.PriceList.VersionNumber))
        {
            var service = servicesById[serviceId];
            var lineTotal = Math.Round(bucket.Quantity * bucket.PriceLine.UnitPrice, 2, MidpointRounding.AwayFromZero);
            var taxAmount = Math.Round(lineTotal * service.TaxRate, 2, MidpointRounding.AwayFromZero);

            subtotal += lineTotal;
            totalTax += taxAmount;

            lineItems.Add(new PaymentSheetLineItem(
                Guid.Empty,
                serviceId,
                service.Code,
                service.Name,
                priceListId,
                bucket.PriceList.Code,
                bucket.PriceList.VersionNumber,
                bucket.PriceLine.Unit,
                bucket.Quantity,
                bucket.PriceLine.UnitPrice,
                lineTotal,
                service.TaxRate,
                taxAmount));
        }

        var preview = new PaymentSheetPreviewResponse(
            customer.Id,
            customer.Code,
            customer.Name,
            contract.Id,
            contract.Code,
            contract.Name,
            period.Id,
            period.PeriodName,
            period.PeriodStart,
            period.PeriodEnd,
            subtotal,
            totalTax,
            subtotal + totalTax,
            lineItems);

        return new PaymentSheetCalculationResult
        {
            Preview = preview,
            StatusCode = StatusCodes.Status200OK,
        };
    }

    private static DateOnly UtcDay(DateTimeOffset value) => DateOnly.FromDateTime(value.UtcDateTime);

    private sealed class GroupedBucket(PriceList priceList, PriceListLine priceLine)
    {
        public PriceList PriceList { get; } = priceList;
        public PriceListLine PriceLine { get; } = priceLine;
        public decimal Quantity { get; set; }
    }
}
