using System.Globalization;
using System.Text.Json;
using Qtkd.Api.Contracts;

namespace Qtkd.Api.Operations;

public sealed record EffectiveContractTermInfo(
    DateOnly Start,
    DateOnly End,
    HashSet<Guid> EffectiveAddendumIds,
    List<string> EffectiveAddendumCodes);

public sealed record OtherPeriodVolumeRef(
    Guid VolumeId,
    Guid PeriodId,
    string PeriodName,
    string? DocumentNumber);

public sealed record PriceListScopeEntry(
    Guid PriceListId,
    string PriceListCode,
    string Status,
    Guid? AddendumId,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    HashSet<Guid> ServiceIds);

public sealed record PreviousPeriodTotals(
    Guid PeriodId,
    string PeriodName,
    IReadOnlyDictionary<Guid, decimal> TotalsByService);

public sealed record ProductionValidationContext(
    ProductionPeriod Period,
    Contract RootContract,
    IReadOnlyList<Contract> ContractAddenda,
    IReadOnlyList<ProductionVolume> PeriodVolumes,
    IReadOnlyDictionary<Guid, (string Code, string Name)> ServicesById,
    IReadOnlyList<OtherPeriodVolumeRef> OtherContractVolumes,
    IReadOnlyList<PriceListScopeEntry> AllContractPriceLists,
    IReadOnlySet<Guid> DeclaredContractServiceIds,
    PreviousPeriodTotals? PreviousPeriod,
    decimal AbnormalThresholdPercent,
    DateOnly TodayUtc,
    DateTimeOffset EvaluatedAt);

/// <summary>
/// Động cơ thuần kiểm tra tính hợp lệ số liệu Sản lượng trong một Kỳ sản lượng (UC-35, PB-37, TASK-85):
/// 1. Trùng số chứng từ trong cùng Hợp đồng / Kỳ.
/// 2. Ngày phát sinh nằm ngoài thời hạn hiệu lực Hợp đồng (tính cả Phụ lục Hiệu lực theo ADR 0014) hoặc ngoài Kỳ sản lượng.
/// 3. Dịch vụ không thuộc phạm vi Hợp đồng / Bảng giá hiệu lực áp dụng tại ngày phát sinh (ADR 0012, ADR 0014, ADR 0018).
/// 4. Khối lượng sản lượng theo Dịch vụ biến động vượt ngưỡng % cấu hình so với kỳ trước liền kề.
/// </summary>
public static class ProductionVolumeDataValidator
{
    private static readonly string[] HistoricalEligiblePriceListStatuses = ["Active", "Superseded", "Expired"];

    /// <summary>
    /// Tính thời hạn hiệu lực hiện hành của Hợp đồng gốc kèm các Phụ lục đã chuyển Hiệu lực (ADR 0013, ADR 0014).
    /// Phụ lục đang ở Nháp, Chờ duyệt, Yêu cầu sửa, Từ chối, Đã hủy hoặc Đã duyệt chưa tới ngày hiệu lực đều không được tính.
    /// </summary>
    public static EffectiveContractTermInfo ResolveEffectiveContractTerm(
        Contract rootContract,
        IEnumerable<Contract> addenda)
    {
        var start = rootContract.EffectiveDate.HasValue
            ? UtcDay(rootContract.EffectiveDate.Value)
            : DateOnly.MinValue;
        var end = rootContract.ExpiryDate.HasValue
            ? UtcDay(rootContract.ExpiryDate.Value)
            : DateOnly.MaxValue;

        var effectiveAddenda = addenda
            .Where(a => a.IsAddendum
                && a.ParentContractId == rootContract.Id
                && IsAddendumEffectiveForContract(rootContract, a))
            .OrderBy(a => a.EffectiveDate ?? DateTimeOffset.MinValue)
            .ThenBy(a => a.CreatedAt)
            .ThenBy(a => a.Code, StringComparer.Ordinal)
            .ToList();

        var ids = new HashSet<Guid>();
        var codes = new List<string>();

        foreach (var addendum in effectiveAddenda)
        {
            ids.Add(addendum.Id);
            codes.Add(addendum.Code);

            if (addendum.EffectiveDate.HasValue)
            {
                var addendumStart = UtcDay(addendum.EffectiveDate.Value);
                if (addendumStart < start)
                {
                    start = addendumStart;
                }
            }

            if (addendum.ExpiryDate.HasValue)
            {
                var addendumEnd = UtcDay(addendum.ExpiryDate.Value);
                var changeTypes = ParseChangeTypes(addendum.ChangeTypes);
                var explicitlyChangesTerm = changeTypes.Contains(AddendumRules.TermChange)
                    || changeTypes.Contains("ExtendTerm");

                if (explicitlyChangesTerm)
                {
                    end = addendumEnd;
                }
                else if (addendumEnd > end)
                {
                    end = addendumEnd;
                }
            }
        }

        return new EffectiveContractTermInfo(start, end, ids, codes);
    }

    public static List<ProductionWarningItem> Evaluate(
        ProductionValidationContext context,
        IReadOnlyList<ProductionWarningItem>? existingWarnings = null)
    {
        if (context.PeriodVolumes.Count == 0)
        {
            return [];
        }

        var term = ResolveEffectiveContractTerm(context.RootContract, context.ContractAddenda);
        var periodStart = UtcDay(context.Period.PeriodStart);
        var periodEnd = UtcDay(context.Period.PeriodEnd);

        var orderedVolumes = context.PeriodVolumes
            .OrderBy(v => v.OccurrenceDate)
            .ThenBy(v => v.CreatedAt)
            .ThenBy(v => v.Id)
            .ToList();

        var rawWarnings = new List<ProductionWarningItem>();

        EvaluateDuplicateDocuments(context, orderedVolumes, rawWarnings);
        EvaluateContractAndPeriodDates(context, orderedVolumes, term, periodStart, periodEnd, rawWarnings);
        EvaluateServiceScope(context, orderedVolumes, term, rawWarnings);
        EvaluateAbnormalQuantities(context, orderedVolumes, rawWarnings);

        if (existingWarnings is null || existingWarnings.Count == 0)
        {
            return rawWarnings;
        }

        var existingByFingerprint = existingWarnings
            .Where(w => !string.IsNullOrWhiteSpace(w.Fingerprint))
            .GroupBy(w => w.Fingerprint, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(x => x.Status == ProductionWarningStatuses.Acknowledged)
                    .ThenByDescending(x => x.DetectedAt)
                    .First(),
                StringComparer.Ordinal);

        var merged = new List<ProductionWarningItem>(rawWarnings.Count);
        foreach (var warning in rawWarnings)
        {
            if (existingByFingerprint.TryGetValue(warning.Fingerprint, out var prev))
            {
                var keepAck = string.Equals(prev.Status, ProductionWarningStatuses.Acknowledged, StringComparison.Ordinal);
                merged.Add(warning with
                {
                    Id = prev.Id != Guid.Empty ? prev.Id : warning.Id,
                    Status = keepAck ? ProductionWarningStatuses.Acknowledged : ProductionWarningStatuses.Open,
                    DetectedAt = prev.DetectedAt != default ? prev.DetectedAt : warning.DetectedAt,
                    AcknowledgedNote = keepAck ? prev.AcknowledgedNote : null,
                    AcknowledgedBy = keepAck ? prev.AcknowledgedBy : null,
                    AcknowledgedByName = keepAck ? prev.AcknowledgedByName : null,
                    AcknowledgedAt = keepAck ? prev.AcknowledgedAt : null,
                });
            }
            else
            {
                merged.Add(warning);
            }
        }

        return merged;
    }

    private static void EvaluateDuplicateDocuments(
        ProductionValidationContext context,
        IReadOnlyList<ProductionVolume> orderedVolumes,
        List<ProductionWarningItem> output)
    {
        var samePeriodGroups = orderedVolumes
            .Where(v => !string.IsNullOrWhiteSpace(v.DocumentNumber))
            .GroupBy(v => NormalizeDocNumber(v.DocumentNumber!), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var otherPeriodGroups = context.OtherContractVolumes
            .Where(v => !string.IsNullOrWhiteSpace(v.DocumentNumber))
            .GroupBy(v => NormalizeDocNumber(v.DocumentNumber!), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        foreach (var volume in orderedVolumes)
        {
            if (string.IsNullOrWhiteSpace(volume.DocumentNumber))
            {
                continue;
            }

            var displayDoc = volume.DocumentNumber.Trim();
            var normDoc = NormalizeDocNumber(displayDoc);

            var samePeriodPeers = samePeriodGroups.TryGetValue(normDoc, out var sameList)
                ? sameList.Where(v => v.Id != volume.Id).ToList()
                : [];
            var otherPeriodPeers = otherPeriodGroups.TryGetValue(normDoc, out var otherList)
                ? otherList
                : [];

            if (samePeriodPeers.Count == 0 && otherPeriodPeers.Count == 0)
            {
                continue;
            }

            var svc = ResolveService(context, volume.ServiceId);
            var relatedIds = samePeriodGroups.TryGetValue(normDoc, out var allInPeriod)
                ? allInPeriod.Select(x => x.Id).Distinct().ToList()
                : [volume.Id];

            var reasons = new List<string>();
            if (samePeriodPeers.Count > 0)
            {
                var peerSummary = string.Join(", ", samePeriodPeers
                    .Take(3)
                    .Select(p =>
                    {
                        var peerSvc = ResolveService(context, p.ServiceId);
                        return $"{peerSvc.Code} ({UtcDay(p.OccurrenceDate):dd/MM/yyyy}, SL {FormatQty(p.Quantity)})";
                    }));
                var suffix = samePeriodPeers.Count > 3 ? $" và {samePeriodPeers.Count - 3} dòng khác" : string.Empty;
                reasons.Add($"trùng với {samePeriodPeers.Count} dòng sản lượng khác trong cùng kỳ \"{context.Period.PeriodName}\": {peerSummary}{suffix}");
            }

            if (otherPeriodPeers.Count > 0)
            {
                var otherPeriodNames = otherPeriodPeers
                    .Select(p => p.PeriodName)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(n => n, StringComparer.Ordinal)
                    .ToList();
                var periodText = string.Join(", ", otherPeriodNames.Select(n => $"\"{n}\""));
                reasons.Add($"đã từng được ghi nhận ở kỳ {periodText} của hợp đồng {context.RootContract.Code}");
            }

            var detail = $"Số chứng từ \"{displayDoc}\" {string.Join("; đồng thời ", reasons)}.";
            var fingerprint = $"DUP:{volume.Id}:{normDoc.ToUpperInvariant()}:{samePeriodPeers.Count}:{otherPeriodPeers.Count}";

            output.Add(new ProductionWarningItem(
                Id: Guid.NewGuid(),
                WarningType: ProductionWarningTypes.DuplicateDocumentNumber,
                Severity: "Warning",
                Status: ProductionWarningStatuses.Open,
                Fingerprint: fingerprint,
                VolumeId: volume.Id,
                RelatedVolumeIds: relatedIds,
                ServiceId: volume.ServiceId,
                ServiceCode: svc.Code,
                ServiceName: svc.Name,
                OccurrenceDate: FormatIsoDate(volume.OccurrenceDate),
                Quantity: volume.Quantity,
                Unit: volume.Unit,
                DocumentNumber: displayDoc,
                Title: "Trùng số chứng từ",
                Detail: detail,
                PreviousServiceTotal: null,
                CurrentServiceTotal: null,
                DeviationPercent: null,
                ThresholdPercent: null,
                PreviousPeriodName: null,
                DetectedAt: context.EvaluatedAt,
                AcknowledgedNote: null,
                AcknowledgedBy: null,
                AcknowledgedByName: null,
                AcknowledgedAt: null));
        }
    }

    private static void EvaluateContractAndPeriodDates(
        ProductionValidationContext context,
        IReadOnlyList<ProductionVolume> orderedVolumes,
        EffectiveContractTermInfo term,
        DateOnly periodStart,
        DateOnly periodEnd,
        List<ProductionWarningItem> output)
    {
        foreach (var volume in orderedVolumes)
        {
            var occDay = UtcDay(volume.OccurrenceDate);
            var outsideContract = occDay < term.Start || occDay > term.End;
            var outsidePeriod = occDay < periodStart || occDay > periodEnd;

            if (!outsideContract && !outsidePeriod)
            {
                continue;
            }

            var svc = ResolveService(context, volume.ServiceId);
            string title;
            string detail;

            if (outsideContract)
            {
                title = "Ngày phát sinh ngoài thời hạn hợp đồng";
                var addendumClause = term.EffectiveAddendumCodes.Count > 0
                    ? $" (đã tính phụ lục hiệu lực {string.Join(", ", term.EffectiveAddendumCodes)})"
                    : string.Empty;
                detail = $"Ngày phát sinh {occDay:dd/MM/yyyy} nằm ngoài thời hạn hiệu lực của hợp đồng {context.RootContract.Code}{addendumClause}: từ {term.Start:dd/MM/yyyy} đến {term.End:dd/MM/yyyy}.";
                if (outsidePeriod)
                {
                    detail += $" Ngày này cũng nằm ngoài khoảng thời gian của kỳ \"{context.Period.PeriodName}\" ({periodStart:dd/MM/yyyy} – {periodEnd:dd/MM/yyyy}).";
                }
            }
            else
            {
                title = "Ngày phát sinh ngoài khoảng thời gian kỳ";
                detail = $"Ngày phát sinh {occDay:dd/MM/yyyy} nằm ngoài khoảng thời gian của kỳ \"{context.Period.PeriodName}\" ({periodStart:dd/MM/yyyy} – {periodEnd:dd/MM/yyyy}).";
            }

            var fingerprint = $"TERM:{volume.Id}:{occDay:yyyy-MM-dd}:{term.Start:yyyy-MM-dd}:{term.End:yyyy-MM-dd}:{periodStart:yyyy-MM-dd}:{periodEnd:yyyy-MM-dd}";

            output.Add(new ProductionWarningItem(
                Id: Guid.NewGuid(),
                WarningType: ProductionWarningTypes.OutOfContractTerm,
                Severity: "Warning",
                Status: ProductionWarningStatuses.Open,
                Fingerprint: fingerprint,
                VolumeId: volume.Id,
                RelatedVolumeIds: [volume.Id],
                ServiceId: volume.ServiceId,
                ServiceCode: svc.Code,
                ServiceName: svc.Name,
                OccurrenceDate: FormatIsoDate(volume.OccurrenceDate),
                Quantity: volume.Quantity,
                Unit: volume.Unit,
                DocumentNumber: volume.DocumentNumber?.Trim(),
                Title: title,
                Detail: detail,
                PreviousServiceTotal: null,
                CurrentServiceTotal: null,
                DeviationPercent: null,
                ThresholdPercent: null,
                PreviousPeriodName: null,
                DetectedAt: context.EvaluatedAt,
                AcknowledgedNote: null,
                AcknowledgedBy: null,
                AcknowledgedByName: null,
                AcknowledgedAt: null));
        }
    }

    private static void EvaluateServiceScope(
        ProductionValidationContext context,
        IReadOnlyList<ProductionVolume> orderedVolumes,
        EffectiveContractTermInfo term,
        List<ProductionWarningItem> output)
    {
        var eligiblePriceLists = context.AllContractPriceLists
            .Where(pl => IsPriceListEffective(pl, term.EffectiveAddendumIds, context.TodayUtc))
            .ToList();

        foreach (var volume in orderedVolumes)
        {
            var occDay = UtcDay(volume.OccurrenceDate);
            var hasCoveringPriceList = eligiblePriceLists.Any(pl =>
                pl.ServiceIds.Contains(volume.ServiceId)
                && pl.EffectiveFrom <= occDay
                && (pl.EffectiveTo is null || occDay <= pl.EffectiveTo.Value));

            if (hasCoveringPriceList)
            {
                continue;
            }

            var svc = ResolveService(context, volume.ServiceId);
            var eligibleWithServiceOtherDates = eligiblePriceLists
                .Where(pl => pl.ServiceIds.Contains(volume.ServiceId))
                .ToList();
            var unapprovedWithService = context.AllContractPriceLists
                .Where(pl => pl.ServiceIds.Contains(volume.ServiceId) && !eligiblePriceLists.Contains(pl))
                .ToList();
            var inDeclaredContractServices = context.DeclaredContractServiceIds.Contains(volume.ServiceId);

            string detail;
            if (eligibleWithServiceOtherDates.Count > 0)
            {
                var ranges = string.Join(", ", eligibleWithServiceOtherDates
                    .Select(pl => $"{pl.PriceListCode} ({pl.EffectiveFrom:dd/MM/yyyy} – {(pl.EffectiveTo.HasValue ? pl.EffectiveTo.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "không thời hạn")})"));
                detail = $"Dịch vụ {svc.Code} ({svc.Name}) không có Bảng giá hiệu lực bao phủ ngày phát sinh {occDay:dd/MM/yyyy} (các bảng giá hiện có: {ranges}).";
            }
            else if (unapprovedWithService.Count > 0)
            {
                var codes = string.Join(", ", unapprovedWithService.Select(pl => pl.PriceListCode).Distinct(StringComparer.Ordinal));
                detail = $"Dịch vụ {svc.Code} ({svc.Name}) chỉ nằm trong Bảng giá hoặc Phụ lục chưa có hiệu lực ({codes}), chưa đủ điều kiện áp dụng tại ngày {occDay:dd/MM/yyyy}.";
            }
            else if (inDeclaredContractServices)
            {
                detail = $"Dịch vụ {svc.Code} ({svc.Name}) có trong hợp đồng {context.RootContract.Code} nhưng chưa có Bảng giá hiệu lực áp dụng tại ngày {occDay:dd/MM/yyyy}.";
            }
            else
            {
                detail = $"Dịch vụ {svc.Code} ({svc.Name}) không thuộc phạm vi Hợp đồng / Bảng giá áp dụng của hợp đồng {context.RootContract.Code}.";
            }

            var fingerprint = $"SVC:{volume.Id}:{volume.ServiceId}:{occDay:yyyy-MM-dd}";

            output.Add(new ProductionWarningItem(
                Id: Guid.NewGuid(),
                WarningType: ProductionWarningTypes.ServiceOutOfScope,
                Severity: "Warning",
                Status: ProductionWarningStatuses.Open,
                Fingerprint: fingerprint,
                VolumeId: volume.Id,
                RelatedVolumeIds: [volume.Id],
                ServiceId: volume.ServiceId,
                ServiceCode: svc.Code,
                ServiceName: svc.Name,
                OccurrenceDate: FormatIsoDate(volume.OccurrenceDate),
                Quantity: volume.Quantity,
                Unit: volume.Unit,
                DocumentNumber: volume.DocumentNumber?.Trim(),
                Title: "Dịch vụ ngoài phạm vi hợp đồng / bảng giá áp dụng",
                Detail: detail,
                PreviousServiceTotal: null,
                CurrentServiceTotal: null,
                DeviationPercent: null,
                ThresholdPercent: null,
                PreviousPeriodName: null,
                DetectedAt: context.EvaluatedAt,
                AcknowledgedNote: null,
                AcknowledgedBy: null,
                AcknowledgedByName: null,
                AcknowledgedAt: null));
        }
    }

    private static void EvaluateAbnormalQuantities(
        ProductionValidationContext context,
        IReadOnlyList<ProductionVolume> orderedVolumes,
        List<ProductionWarningItem> output)
    {
        if (context.PreviousPeriod is null || context.PreviousPeriod.TotalsByService.Count == 0)
        {
            return;
        }

        var threshold = context.AbnormalThresholdPercent > 0m
            ? context.AbnormalThresholdPercent
            : ProductionValidationRules.DefaultAbnormalThresholdPercent;

        var groups = orderedVolumes
            .GroupBy(v => v.ServiceId)
            .OrderBy(g => ResolveService(context, g.Key).Code, StringComparer.Ordinal);

        foreach (var group in groups)
        {
            if (!context.PreviousPeriod.TotalsByService.TryGetValue(group.Key, out var prevTotal) || prevTotal <= 0m)
            {
                continue;
            }

            var currentTotal = group.Sum(v => v.Quantity);
            var signedPercent = ((currentTotal - prevTotal) / prevTotal) * 100m;
            var absPercent = Math.Abs(signedPercent);

            if (absPercent <= threshold)
            {
                continue;
            }

            var primary = group
                .OrderByDescending(v => v.Quantity)
                .ThenBy(v => v.OccurrenceDate)
                .ThenBy(v => v.Id)
                .First();
            var relatedIds = group.Select(v => v.Id).ToList();
            var svc = ResolveService(context, group.Key);

            var roundedSigned = Math.Round(signedPercent, 2, MidpointRounding.AwayFromZero);
            var roundedAbs = Math.Round(absPercent, 2, MidpointRounding.AwayFromZero);
            var direction = signedPercent >= 0m ? "tăng" : "giảm";

            var detail = $"Tổng sản lượng dịch vụ {svc.Code} ({svc.Name}) trong kỳ đạt {FormatQty(currentTotal)} {primary.Unit}, "
                + $"{direction} {roundedAbs.ToString("0.##", CultureInfo.InvariantCulture)}% so với kỳ trước \"{context.PreviousPeriod.PeriodName}\" "
                + $"({FormatQty(prevTotal)} {primary.Unit}), vượt ngưỡng cảnh báo {threshold.ToString("0.##", CultureInfo.InvariantCulture)}%.";

            var fingerprint = string.Create(
                CultureInfo.InvariantCulture,
                $"ABN:{group.Key}:{currentTotal:0.####}:{prevTotal:0.####}:{threshold:0.##}");

            output.Add(new ProductionWarningItem(
                Id: Guid.NewGuid(),
                WarningType: ProductionWarningTypes.AbnormalQuantity,
                Severity: "Warning",
                Status: ProductionWarningStatuses.Open,
                Fingerprint: fingerprint,
                VolumeId: primary.Id,
                RelatedVolumeIds: relatedIds,
                ServiceId: group.Key,
                ServiceCode: svc.Code,
                ServiceName: svc.Name,
                OccurrenceDate: FormatIsoDate(primary.OccurrenceDate),
                Quantity: primary.Quantity,
                Unit: primary.Unit,
                DocumentNumber: primary.DocumentNumber?.Trim(),
                Title: "Khối lượng sản lượng biến động bất thường",
                Detail: detail,
                PreviousServiceTotal: prevTotal,
                CurrentServiceTotal: currentTotal,
                DeviationPercent: roundedSigned,
                ThresholdPercent: threshold,
                PreviousPeriodName: context.PreviousPeriod.PeriodName,
                DetectedAt: context.EvaluatedAt,
                AcknowledgedNote: null,
                AcknowledgedBy: null,
                AcknowledgedByName: null,
                AcknowledgedAt: null));
        }
    }

    private static bool IsAddendumEffectiveForContract(Contract rootContract, Contract addendum) =>
        addendum.Status == ContractStatus.Active
        || (rootContract.Status == ContractStatus.Expired && addendum.Status == ContractStatus.Expired);

    private static bool IsPriceListEffective(
        PriceListScopeEntry priceList,
        IReadOnlySet<Guid> effectiveAddendumIds,
        DateOnly todayUtc)
    {
        if (priceList.AddendumId.HasValue && !effectiveAddendumIds.Contains(priceList.AddendumId.Value))
        {
            return false;
        }

        return HistoricalEligiblePriceListStatuses.Contains(priceList.Status, StringComparer.Ordinal)
            || (string.Equals(priceList.Status, "Approved", StringComparison.Ordinal) && priceList.EffectiveFrom <= todayUtc);
    }

    private static HashSet<string> ParseChangeTypes(string? rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return [];
        }

        try
        {
            var list = JsonSerializer.Deserialize<List<string>>(rawJson);
            return list is null
                ? []
                : new HashSet<string>(list.Where(s => !string.IsNullOrWhiteSpace(s)), StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static (string Code, string Name) ResolveService(ProductionValidationContext context, Guid serviceId) =>
        context.ServicesById.TryGetValue(serviceId, out var svc)
            ? svc
            : (serviceId.ToString("N")[..8].ToUpperInvariant(), "Dịch vụ không xác định");

    private static string NormalizeDocNumber(string value) => value.Trim();

    private static string FormatQty(decimal value) =>
        value.ToString("0.####", CultureInfo.InvariantCulture);

    public static DateOnly UtcDay(DateTimeOffset value) =>
        DateOnly.FromDateTime(value.UtcDateTime);

    public static string FormatIsoDate(DateTimeOffset value) =>
        UtcDay(value).ToString(ProductionVolumeRules.DateFormat, CultureInfo.InvariantCulture);

    public static string FormatIsoDate(DateOnly value) =>
        value.ToString(ProductionVolumeRules.DateFormat, CultureInfo.InvariantCulture);
}
