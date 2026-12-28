using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Contracts;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.CustomerPortal;

public record CustomerPortalPriceListLineDto(
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string Unit,
    string UnitPrice,
    string? Note,
    string? PreviousUnitPrice = null,
    Guid? ServiceGroupId = null,
    string? ServiceGroupName = null);

public record CustomerPortalPriceListItemDto(
    Guid Id,
    string Code,
    int VersionNumber,
    Guid? PreviousVersionId,
    string Status,
    bool IsCurrent,
    Guid? ContractId,
    string? ContractCode,
    string? ContractName,
    Guid? ServiceGroupId,
    string? ServiceGroupName,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo,
    string? Note,
    bool HasHistory,
    IReadOnlyList<CustomerPortalPriceListLineDto> Lines);

public record CustomerPortalPriceListDetailDto(
    Guid Id,
    string Code,
    int VersionNumber,
    Guid? PreviousVersionId,
    string? PreviousVersionCode,
    int? PreviousVersionNumber,
    string Status,
    bool IsCurrent,
    Guid? ContractId,
    string? ContractCode,
    string? ContractName,
    Guid? ServiceGroupId,
    string? ServiceGroupName,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo,
    string? Note,
    bool HasHistory,
    IReadOnlyList<CustomerPortalPriceListLineDto> Lines);

public record CustomerPortalPriceListVersionEntryDto(
    Guid Id,
    string Code,
    int VersionNumber,
    Guid? PreviousVersionId,
    string Status,
    bool IsCurrent,
    string? ContractCode,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo,
    int LineCount);

public record CustomerPortalPriceListVersionsDto(
    Guid PriceListId,
    bool HasHistory,
    IReadOnlyList<CustomerPortalPriceListVersionEntryDto> Versions);

/// <summary>
/// Truy vấn chỉ đọc Bảng giá đang áp dụng, đã duyệt chờ áp dụng và lịch sử phiên bản cho Cổng khách hàng (TASK-36, PB-58, UC-57).
/// Mọi truy vấn đều lọc cứng theo <c>customerId</c> từ phiên đăng nhập (<see cref="ICurrentCustomer"/>)
/// và chỉ hiển thị Bảng giá đã qua phê duyệt (<c>Approved</c>, <c>Active</c>, <c>Superseded</c>, <c>Expired</c>).
/// <c>Approved</c> hiện ngay sau khi duyệt nhưng chưa phải bảng giá hiện hành (<c>IsCurrent = false</c>).
/// </summary>
public sealed class CustomerPortalPriceListService(AppDbContext db)
{
    private static readonly string[] VisibleDbStatuses = ["Approved", "Active", "Superseded", "Expired"];

    public async Task<IReadOnlyList<CustomerPortalPriceListItemDto>> ListAsync(
        Guid customerId,
        bool includeHistory,
        Guid? contractId,
        Guid? serviceGroupId,
        CancellationToken cancellationToken)
    {
        var todayUtc = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        var allVisible = await LoadVisibleRowsAsync(customerId, cancellationToken);

        if (allVisible.Count == 0)
            return [];

        if (contractId.HasValue)
        {
            var ownsVisibleContract = await db.Set<Contract>().AsNoTracking()
                .AnyAsync(c => c.Id == contractId.Value
                    && c.CustomerId == customerId
                    && (c.Status == ContractStatus.Active
                        || c.Status == ContractStatus.Approved
                        || c.Status == ContractStatus.Expired),
                    cancellationToken);
            if (!ownsVisibleContract)
                return [];
        }

        var chainSizes = ComputeChainSizes(allVisible);

        HashSet<Guid>? matchingByLineGroup = null;
        if (serviceGroupId.HasValue)
        {
            var candidateIds = allVisible
                .Where(p => MatchesContract(p, contractId) && p.ServiceGroupId != serviceGroupId.Value)
                .Select(p => p.Id)
                .ToArray();

            matchingByLineGroup = candidateIds.Length == 0
                ? []
                : (await (from line in db.Set<PriceListLine>().AsNoTracking()
                          join service in db.Set<Service>().AsNoTracking() on line.ServiceId equals service.Id
                          where candidateIds.Contains(line.PriceListId) && service.ServiceGroupId == serviceGroupId.Value
                          select line.PriceListId)
                    .Distinct()
                    .ToListAsync(cancellationToken))
                    .ToHashSet();
        }

        var filtered = allVisible
            .Where(p => MatchesContract(p, contractId)
                && (!serviceGroupId.HasValue
                    || p.ServiceGroupId == serviceGroupId.Value
                    || (matchingByLineGroup is not null && matchingByLineGroup.Contains(p.Id))))
            .Select(p =>
            {
                var effectiveStatus = ResolveEffectiveStatus(p.Status, p.EffectiveTo, todayUtc);
                return (Row: p, Status: effectiveStatus, IsCurrent: effectiveStatus == "Active");
            })
            .Where(item => includeHistory || item.IsCurrent)
            .OrderByDescending(item => item.IsCurrent)
            .ThenByDescending(item => item.Row.EffectiveFrom)
            .ThenByDescending(item => item.Row.VersionNumber)
            .ThenByDescending(item => item.Row.Code)
            .ToList();

        if (filtered.Count == 0)
            return [];

        var selectedIds = filtered.Select(x => x.Row.Id).ToArray();
        var contractIds = filtered.Where(x => x.Row.ContractId.HasValue).Select(x => x.Row.ContractId!.Value).Distinct().ToArray();
        var groupIds = filtered.Where(x => x.Row.ServiceGroupId.HasValue).Select(x => x.Row.ServiceGroupId!.Value).Distinct().ToArray();

        var contracts = contractIds.Length == 0
            ? new Dictionary<Guid, (string Code, string Name)>()
            : await db.Set<Contract>().AsNoTracking()
                .Where(c => c.CustomerId == customerId && contractIds.Contains(c.Id))
                .Select(c => new { c.Id, c.Code, c.Name })
                .ToDictionaryAsync(c => c.Id, c => (c.Code, c.Name), cancellationToken);

        var groups = groupIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Set<ServiceGroup>().AsNoTracking()
                .Where(g => groupIds.Contains(g.Id))
                .Select(g => new { g.Id, g.Name })
                .ToDictionaryAsync(g => g.Id, g => g.Name, cancellationToken);

        var linesByPriceList = await LoadLinesByPriceListAsync(selectedIds, cancellationToken);

        return filtered.Select(item =>
        {
            var row = item.Row;
            (string Code, string Name)? contractInfo = row.ContractId is { } cid && contracts.TryGetValue(cid, out var foundContract)
                ? foundContract
                : null;
            var groupName = row.ServiceGroupId is { } gid && groups.TryGetValue(gid, out var foundGroup)
                ? foundGroup
                : null;
            var lines = linesByPriceList.TryGetValue(row.Id, out var rowLines)
                ? rowLines
                : Array.Empty<CustomerPortalPriceListLineDto>();

            return new CustomerPortalPriceListItemDto(
                row.Id,
                row.Code,
                row.VersionNumber,
                row.PreviousVersionId,
                item.Status,
                item.IsCurrent,
                row.ContractId,
                contractInfo?.Code,
                contractInfo?.Name,
                row.ServiceGroupId,
                groupName,
                row.EffectiveFrom,
                row.EffectiveTo,
                row.Note,
                chainSizes.TryGetValue(row.Id, out var size) && size > 1,
                lines);
        }).ToList();
    }

    public async Task<CustomerPortalPriceListDetailDto?> GetDetailAsync(
        Guid customerId,
        Guid priceListId,
        CancellationToken cancellationToken)
    {
        var todayUtc = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        var allVisible = await LoadVisibleRowsAsync(customerId, cancellationToken);

        var (byId, childrenByParent) = BuildVersionGraph(allVisible);
        if (!byId.TryGetValue(priceListId, out var target))
            return null;

        var chain = CollectChainIds(priceListId, byId, childrenByParent);
        var effectiveStatus = ResolveEffectiveStatus(target.Status, target.EffectiveTo, todayUtc);
        var isCurrent = effectiveStatus == "Active";

        (string Code, string Name)? contractInfo = null;
        if (target.ContractId is { } contractId)
        {
            var contract = await db.Set<Contract>().AsNoTracking()
                .Where(c => c.Id == contractId && c.CustomerId == customerId)
                .Select(c => new { c.Code, c.Name })
                .SingleOrDefaultAsync(cancellationToken);
            if (contract is not null)
                contractInfo = (contract.Code, contract.Name);
        }

        string? groupName = null;
        if (target.ServiceGroupId is { } serviceGroupId)
        {
            groupName = await db.Set<ServiceGroup>().AsNoTracking()
                .Where(g => g.Id == serviceGroupId)
                .Select(g => g.Name)
                .SingleOrDefaultAsync(cancellationToken);
        }

        PriceListRow? visiblePrevious = target.PreviousVersionId is { } prevId && byId.TryGetValue(prevId, out var prevRow)
            ? prevRow
            : null;

        Dictionary<Guid, decimal>? prevPrices = null;
        if (visiblePrevious is not null)
        {
            prevPrices = await db.Set<PriceListLine>().AsNoTracking()
                .Where(l => l.PriceListId == visiblePrevious.Id)
                .ToDictionaryAsync(l => l.ServiceId, l => l.UnitPrice, cancellationToken);
        }

        var rawLines = await (from line in db.Set<PriceListLine>().AsNoTracking()
                              join service in db.Set<Service>().AsNoTracking() on line.ServiceId equals service.Id
                              join serviceGroup in db.Set<ServiceGroup>().AsNoTracking() on service.ServiceGroupId equals serviceGroup.Id
                              where line.PriceListId == target.Id
                              orderby service.Code
                              select new
                              {
                                  line.ServiceId,
                                  service.Code,
                                  service.Name,
                                  line.Unit,
                                  line.UnitPrice,
                                  line.Note,
                                  service.ServiceGroupId,
                                  ServiceGroupName = serviceGroup.Name
                              }).ToListAsync(cancellationToken);

        var lines = rawLines.Select(line =>
        {
            string? previousPrice = null;
            if (prevPrices is not null && prevPrices.TryGetValue(line.ServiceId, out var prevUnitPrice))
            {
                previousPrice = FormatPrice(prevUnitPrice);
            }

            return new CustomerPortalPriceListLineDto(
                line.ServiceId,
                line.Code,
                line.Name,
                line.Unit,
                FormatPrice(line.UnitPrice),
                line.Note,
                previousPrice,
                line.ServiceGroupId,
                line.ServiceGroupName);
        }).ToList();

        return new CustomerPortalPriceListDetailDto(
            target.Id,
            target.Code,
            target.VersionNumber,
            visiblePrevious?.Id,
            visiblePrevious?.Code,
            visiblePrevious?.VersionNumber,
            effectiveStatus,
            isCurrent,
            target.ContractId,
            contractInfo?.Code,
            contractInfo?.Name,
            target.ServiceGroupId,
            groupName,
            target.EffectiveFrom,
            target.EffectiveTo,
            target.Note,
            chain.Count > 1,
            lines);
    }

    public async Task<CustomerPortalPriceListVersionsDto?> GetVersionsAsync(
        Guid customerId,
        Guid priceListId,
        CancellationToken cancellationToken)
    {
        var todayUtc = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        var allVisible = await LoadVisibleRowsAsync(customerId, cancellationToken);

        var (byId, childrenByParent) = BuildVersionGraph(allVisible);
        if (!byId.ContainsKey(priceListId))
            return null;

        var chainIds = CollectChainIds(priceListId, byId, childrenByParent);
        var chainRows = chainIds.Select(id => byId[id])
            .OrderByDescending(p => p.VersionNumber)
            .ThenByDescending(p => p.EffectiveFrom)
            .ThenByDescending(p => p.Code)
            .ToList();

        var contractIds = chainRows.Where(x => x.ContractId.HasValue).Select(x => x.ContractId!.Value).Distinct().ToArray();
        var contractCodes = contractIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Set<Contract>().AsNoTracking()
                .Where(c => c.CustomerId == customerId && contractIds.Contains(c.Id))
                .Select(c => new { c.Id, c.Code })
                .ToDictionaryAsync(c => c.Id, c => c.Code, cancellationToken);

        var lineCounts = await db.Set<PriceListLine>().AsNoTracking()
            .Where(l => chainIds.Contains(l.PriceListId))
            .GroupBy(l => l.PriceListId)
            .Select(g => new { PriceListId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PriceListId, x => x.Count, cancellationToken);

        var versions = chainRows.Select(row =>
        {
            var effectiveStatus = ResolveEffectiveStatus(row.Status, row.EffectiveTo, todayUtc);
            return new CustomerPortalPriceListVersionEntryDto(
                row.Id,
                row.Code,
                row.VersionNumber,
                row.PreviousVersionId.HasValue && byId.ContainsKey(row.PreviousVersionId.Value) ? row.PreviousVersionId : null,
                effectiveStatus,
                effectiveStatus == "Active",
                row.ContractId.HasValue && contractCodes.TryGetValue(row.ContractId.Value, out var code) ? code : null,
                row.EffectiveFrom,
                row.EffectiveTo,
                lineCounts.GetValueOrDefault(row.Id, 0));
        }).ToList();

        return new CustomerPortalPriceListVersionsDto(
            priceListId,
            versions.Count > 1,
            versions);
    }

    private Task<List<PriceListRow>> LoadVisibleRowsAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.Set<PriceList>().AsNoTracking()
            .Where(p => p.CustomerId == customerId && VisibleDbStatuses.Contains(p.Status))
            .Select(p => new PriceListRow(
                p.Id,
                p.Code,
                p.VersionNumber,
                p.PreviousVersionId,
                p.Status,
                p.ContractId,
                p.ServiceGroupId,
                p.EffectiveFrom,
                p.EffectiveTo,
                p.Note))
            .ToListAsync(cancellationToken);

    private async Task<Dictionary<Guid, IReadOnlyList<CustomerPortalPriceListLineDto>>> LoadLinesByPriceListAsync(
        Guid[] priceListIds,
        CancellationToken cancellationToken)
    {
        var rawLines = await (from line in db.Set<PriceListLine>().AsNoTracking()
                              join service in db.Set<Service>().AsNoTracking() on line.ServiceId equals service.Id
                              join serviceGroup in db.Set<ServiceGroup>().AsNoTracking() on service.ServiceGroupId equals serviceGroup.Id
                              where priceListIds.Contains(line.PriceListId)
                              orderby service.Code
                              select new
                              {
                                  line.PriceListId,
                                  line.ServiceId,
                                  service.Code,
                                  service.Name,
                                  line.Unit,
                                  line.UnitPrice,
                                  line.Note,
                                  service.ServiceGroupId,
                                  ServiceGroupName = serviceGroup.Name
                              }).ToListAsync(cancellationToken);

        return rawLines
            .GroupBy(x => x.PriceListId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<CustomerPortalPriceListLineDto>)g.Select(x => new CustomerPortalPriceListLineDto(
                    x.ServiceId,
                    x.Code,
                    x.Name,
                    x.Unit,
                    FormatPrice(x.UnitPrice),
                    x.Note,
                    null,
                    x.ServiceGroupId,
                    x.ServiceGroupName)).ToList());
    }

    private static bool MatchesContract(PriceListRow row, Guid? contractId) =>
        !contractId.HasValue || row.ContractId == contractId.Value || row.ContractId is null;

    private static string ResolveEffectiveStatus(string dbStatus, DateTimeOffset? effectiveTo, DateOnly todayUtc) =>
        dbStatus is "Active" or "Approved"
        && effectiveTo.HasValue
        && DateOnly.FromDateTime(effectiveTo.Value.UtcDateTime) < todayUtc
            ? "Expired"
            : dbStatus;

    private static string FormatPrice(decimal unitPrice) =>
        unitPrice.ToString("0.00", CultureInfo.InvariantCulture);

    private static (Dictionary<Guid, PriceListRow> ById, ILookup<Guid, Guid> ChildrenByParent) BuildVersionGraph(
        IReadOnlyList<PriceListRow> visibleRows) =>
        (visibleRows.ToDictionary(p => p.Id),
            visibleRows
                .Where(p => p.PreviousVersionId.HasValue)
                .ToLookup(p => p.PreviousVersionId!.Value, p => p.Id));

    private static Dictionary<Guid, int> ComputeChainSizes(IReadOnlyList<PriceListRow> visibleRows)
    {
        var (byId, childrenByParent) = BuildVersionGraph(visibleRows);
        var sizes = new Dictionary<Guid, int>(visibleRows.Count);
        foreach (var row in visibleRows)
        {
            if (sizes.ContainsKey(row.Id))
                continue;

            var chain = CollectChainIds(row.Id, byId, childrenByParent);
            foreach (var id in chain)
            {
                sizes[id] = chain.Count;
            }
        }

        return sizes;
    }

    private static HashSet<Guid> CollectChainIds(
        Guid startId,
        IReadOnlyDictionary<Guid, PriceListRow> byId,
        ILookup<Guid, Guid> childrenByParent)
    {
        var visited = new HashSet<Guid>();
        var queue = new Queue<Guid>();
        if (byId.ContainsKey(startId))
        {
            visited.Add(startId);
            queue.Enqueue(startId);
        }

        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            var current = byId[currentId];

            if (current.PreviousVersionId is { } prevId
                && byId.ContainsKey(prevId)
                && visited.Add(prevId))
            {
                queue.Enqueue(prevId);
            }

            foreach (var childId in childrenByParent[currentId])
            {
                if (visited.Add(childId))
                {
                    queue.Enqueue(childId);
                }
            }
        }

        return visited;
    }

    private sealed record PriceListRow(
        Guid Id,
        string Code,
        int VersionNumber,
        Guid? PreviousVersionId,
        string Status,
        Guid? ContractId,
        Guid? ServiceGroupId,
        DateTimeOffset EffectiveFrom,
        DateTimeOffset? EffectiveTo,
        string? Note);
}
