using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Operations;

/// <summary>
/// Nghiệp vụ Kiểm tra tính hợp lệ số liệu Sản lượng và xử lý cảnh báo trên Kỳ sản lượng (UC-35, PB-37, TASK-85).
/// Thiết kế: docs/sequence-diagram/uc-35-validate-production-volume.md.
/// </summary>
public sealed class ProductionValidationOperations(
    AppDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock,
    IConfiguration configuration)
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public async Task<OperationsOutcome<ProductionValidationResult>> GetWarningsAsync(
        Guid periodId,
        CancellationToken ct)
    {
        var period = await db.Set<ProductionPeriod>().AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == periodId, ct);
        if (period is null)
        {
            return new(Failure: NotFoundProblem("Kỳ sản lượng không tồn tại", "Không tìm thấy kỳ sản lượng đã chọn."));
        }

        var rootContract = await db.Set<Contract>().AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == period.ContractId, ct);
        if (rootContract is null)
        {
            return new(Failure: NotFoundProblem("Hợp đồng không tồn tại", "Không tìm thấy hợp đồng gắn với kỳ sản lượng."));
        }

        var addenda = await db.Set<Contract>().AsNoTracking()
            .Where(a => a.IsAddendum && a.ParentContractId == rootContract.Id)
            .ToListAsync(ct);

        var term = ProductionVolumeDataValidator.ResolveEffectiveContractTerm(rootContract, addenda);
        var threshold = ResolveConfiguredThresholdPercent();

        var volumeTimestamps = await db.Set<ProductionVolume>().AsNoTracking()
            .Where(v => v.PeriodId == period.Id)
            .Select(v => new { v.CreatedAt, v.AdjustedAt })
            .ToListAsync(ct);

        var volumeCount = volumeTimestamps.Count;
        var previousPeriod = await FindPreviousPeriodHeaderAsync(period, ct);
        var lastValidatedAt = await FindLastValidatedAtAsync(period.Id, ct);
        var storedWarnings = ParseStoredWarnings(period.Warnings);
        var hasValidated = lastValidatedAt.HasValue || storedWarnings.Count > 0;

        var latestVolumeMutation = volumeTimestamps.Count > 0
            ? volumeTimestamps.Max(v => v.AdjustedAt.HasValue && v.AdjustedAt.Value > v.CreatedAt ? v.AdjustedAt.Value : v.CreatedAt)
            : (DateTimeOffset?)null;

        var isStale = hasValidated
            && lastValidatedAt.HasValue
            && latestVolumeMutation.HasValue
            && latestVolumeMutation.Value > lastValidatedAt.Value;

        var result = BuildValidationResult(
            period,
            rootContract,
            term,
            volumeCount,
            threshold,
            previousPeriod?.Id,
            previousPeriod?.PeriodName,
            hasValidated,
            isStale,
            lastValidatedAt,
            storedWarnings);

        return new(Data: result);
    }

    public async Task<OperationsOutcome<ProductionValidationResult>> ValidatePeriodAsync(
        Guid periodId,
        string? ipAddress,
        CancellationToken ct)
    {
        if (!HasValidationWritePermission())
        {
            return new(Failure: ForbiddenProblem(
                "Không có quyền kiểm tra dữ liệu sản lượng",
                "Chức năng này chỉ dành cho nhân sự được cấp quyền nhập hoặc đối soát sản lượng."));
        }

        var now = clock.GetUtcNow();
        var threshold = ResolveConfiguredThresholdPercent();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var period = await LockPeriodRowAsync(periodId, ct);
        if (period is null)
        {
            return new(Failure: NotFoundProblem("Kỳ sản lượng không tồn tại", "Không tìm thấy kỳ sản lượng cần kiểm tra."));
        }

        // UC-35 A6c: Kỳ đã bị khóa chỉ cho xem cảnh báo đã lưu qua GET /warnings, không chạy kiểm tra lại làm lệch trạng thái.
        if (period.IsLocked)
        {
            return new(Failure: ConflictProblem(
                "Kỳ sản lượng đã khóa",
                "Kỳ sản lượng đã bị khóa, hệ thống chỉ cho phép xem cảnh báo đã lưu và không cho phép chạy kiểm tra lại.",
                "PeriodLocked"));
        }

        var contextOutcome = await LoadValidationContextAsync(period, threshold, now, ct);
        if (contextOutcome.Failure is not null)
        {
            return new(Failure: contextOutcome.Failure);
        }

        var context = contextOutcome.Data!;
        var term = ProductionVolumeDataValidator.ResolveEffectiveContractTerm(context.RootContract, context.ContractAddenda);

        // UC-35 A2: Kỳ chưa có dữ liệu sản lượng -> trả 200 OK kèm thông báo không có dữ liệu để kiểm tra.
        if (context.PeriodVolumes.Count == 0)
        {
            if (!string.Equals(period.Warnings, "[]", StringComparison.Ordinal))
            {
                period.Warnings = "[]";
                period.UpdatedAt = now;
                await db.SaveChangesAsync(ct);
            }

            await transaction.CommitAsync(ct);

            var emptyResult = BuildValidationResult(
                period,
                context.RootContract,
                term,
                totalVolumeRows: 0,
                threshold,
                context.PreviousPeriod?.PeriodId,
                context.PreviousPeriod?.PeriodName,
                hasValidated: false,
                isStale: false,
                lastValidatedAt: null,
                warnings: []);
            return new(Data: emptyResult);
        }

        var existingWarnings = ParseStoredWarnings(period.Warnings);
        var evaluatedWarnings = ProductionVolumeDataValidator.Evaluate(context, existingWarnings);

        period.Warnings = JsonSerializer.Serialize(evaluatedWarnings, WebJson);
        period.UpdatedAt = now;

        var openCount = evaluatedWarnings.Count(w => w.Status == ProductionWarningStatuses.Open);
        var auditNote = evaluatedWarnings.Count == 0
            ? $"Kiểm tra dữ liệu sản lượng kỳ \"{period.PeriodName}\": {context.PeriodVolumes.Count} dòng hợp lệ, không phát sinh cảnh báo."
            : $"Kiểm tra dữ liệu sản lượng kỳ \"{period.PeriodName}\": phát hiện {evaluatedWarnings.Count} cảnh báo ({openCount} chờ xử lý) trên {context.PeriodVolumes.Count} dòng sản lượng.";

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = currentUser.Id,
            Action = "ValidateProductionPeriod",
            EntityType = nameof(ProductionPeriod),
            EntityId = period.Id,
            EntityCode = context.RootContract.Code,
            Note = auditNote,
            IpAddress = ipAddress,
            CreatedAt = now,
        });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var result = BuildValidationResult(
            period,
            context.RootContract,
            term,
            context.PeriodVolumes.Count,
            threshold,
            context.PreviousPeriod?.PeriodId,
            context.PreviousPeriod?.PeriodName,
            hasValidated: true,
            isStale: false,
            lastValidatedAt: now,
            warnings: evaluatedWarnings);

        return new(Data: result);
    }

    public async Task<OperationsOutcome<ProductionValidationResult>> AcknowledgeWarningAsync(
        Guid periodId,
        Guid warningId,
        AcknowledgeProductionWarningRequest? request,
        string? ipAddress,
        CancellationToken ct)
    {
        if (!HasValidationWritePermission())
        {
            return new(Failure: ForbiddenProblem(
                "Không có quyền xử lý cảnh báo sản lượng",
                "Chức năng này chỉ dành cho nhân sự được cấp quyền nhập hoặc đối soát sản lượng."));
        }

        var note = request?.Note?.Trim();
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(note))
        {
            errors["note"] = ["Vui lòng nhập ghi chú xác nhận khi bỏ qua cảnh báo."];
        }
        else if (note.Length > ProductionValidationRules.MaxAcknowledgeNoteLength)
        {
            errors["note"] = [$"Ghi chú tối đa {ProductionValidationRules.MaxAcknowledgeNoteLength} ký tự."];
        }

        if (errors.Count > 0)
        {
            return new(Failure: ValidationFailure(errors));
        }

        var now = clock.GetUtcNow();
        var threshold = ResolveConfiguredThresholdPercent();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var period = await LockPeriodRowAsync(periodId, ct);
        if (period is null)
        {
            return new(Failure: NotFoundProblem("Kỳ sản lượng không tồn tại", "Không tìm thấy kỳ sản lượng đã chọn."));
        }

        // UC-35 A6c: Kỳ đã bị khóa chỉ cho xem cảnh báo, không cho cập nhật trực tiếp.
        if (period.IsLocked)
        {
            return new(Failure: ConflictProblem(
                "Kỳ sản lượng đã khóa",
                "Kỳ sản lượng đã bị khóa, hệ thống chỉ cho phép xem cảnh báo và không cho phép xử lý trực tiếp.",
                "PeriodLocked"));
        }

        var rootContract = await db.Set<Contract>().AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == period.ContractId, ct);
        if (rootContract is null)
        {
            return new(Failure: NotFoundProblem("Hợp đồng không tồn tại", "Không tìm thấy hợp đồng gắn với kỳ sản lượng."));
        }

        var warnings = ParseStoredWarnings(period.Warnings);
        var index = warnings.FindIndex(w => w.Id == warningId);
        if (index < 0)
        {
            return new(Failure: NotFoundProblem(
                "Cảnh báo không tồn tại",
                "Không tìm thấy cảnh báo cần xác nhận trong kỳ sản lượng này."));
        }

        var actorName = await db.Set<User>().AsNoTracking()
            .Where(u => u.Id == currentUser.Id)
            .Select(u => u.FullName)
            .SingleOrDefaultAsync(ct);

        var target = warnings[index];
        var previousStatus = target.Status;
        var updatedWarning = target with
        {
            Status = ProductionWarningStatuses.Acknowledged,
            AcknowledgedNote = note,
            AcknowledgedBy = currentUser.Id,
            AcknowledgedByName = actorName,
            AcknowledgedAt = now,
        };
        warnings[index] = updatedWarning;

        period.Warnings = JsonSerializer.Serialize(warnings, WebJson);
        period.UpdatedAt = now;

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = currentUser.Id,
            Action = "AcknowledgeProductionWarning",
            EntityType = nameof(ProductionPeriod),
            EntityId = period.Id,
            EntityCode = rootContract.Code,
            StatusBefore = previousStatus,
            StatusAfter = ProductionWarningStatuses.Acknowledged,
            Note = $"Xác nhận cảnh báo [{updatedWarning.WarningType}] chứng từ {updatedWarning.DocumentNumber ?? "—"} ({updatedWarning.ServiceCode}): {note}",
            IpAddress = ipAddress,
            CreatedAt = now,
        });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var addenda = await db.Set<Contract>().AsNoTracking()
            .Where(a => a.IsAddendum && a.ParentContractId == rootContract.Id)
            .ToListAsync(ct);
        var term = ProductionVolumeDataValidator.ResolveEffectiveContractTerm(rootContract, addenda);
        var volumeCount = await db.Set<ProductionVolume>().AsNoTracking()
            .CountAsync(v => v.PeriodId == period.Id, ct);
        var previousPeriod = await FindPreviousPeriodHeaderAsync(period, ct);
        var lastValidatedAt = await FindLastValidatedAtAsync(period.Id, ct) ?? now;

        var result = BuildValidationResult(
            period,
            rootContract,
            term,
            volumeCount,
            threshold,
            previousPeriod?.Id,
            previousPeriod?.PeriodName,
            hasValidated: true,
            isStale: false,
            lastValidatedAt,
            warnings);

        return new(Data: result);
    }

    private async Task<OperationsOutcome<ProductionValidationContext>> LoadValidationContextAsync(
        ProductionPeriod period,
        decimal thresholdPercent,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var rootContract = await db.Set<Contract>().AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == period.ContractId, ct);
        if (rootContract is null)
        {
            return new(Failure: NotFoundProblem("Hợp đồng không tồn tại", "Không tìm thấy hợp đồng gắn với kỳ sản lượng."));
        }

        var addenda = await db.Set<Contract>().AsNoTracking()
            .Where(a => a.IsAddendum && a.ParentContractId == rootContract.Id)
            .ToListAsync(ct);

        var periodVolumes = await db.Set<ProductionVolume>().AsNoTracking()
            .Where(v => v.PeriodId == period.Id)
            .OrderBy(v => v.OccurrenceDate)
            .ThenBy(v => v.CreatedAt)
            .ThenBy(v => v.Id)
            .ToListAsync(ct);

        if (periodVolumes.Count == 0)
        {
            return new(Data: new ProductionValidationContext(
                period,
                rootContract,
                addenda,
                periodVolumes,
                new Dictionary<Guid, (string Code, string Name)>(),
                [],
                [],
                new HashSet<Guid>(),
                null,
                thresholdPercent,
                ProductionVolumeDataValidator.UtcDay(now),
                now));
        }

        var hasAnyDocumentNumber = periodVolumes.Any(v => !string.IsNullOrWhiteSpace(v.DocumentNumber));
        var otherContractVolumes = hasAnyDocumentNumber
            ? await (
                from v in db.Set<ProductionVolume>().AsNoTracking()
                join p in db.Set<ProductionPeriod>().AsNoTracking() on v.PeriodId equals p.Id
                where p.ContractId == rootContract.Id
                    && p.Id != period.Id
                    && v.DocumentNumber != null
                    && v.DocumentNumber != ""
                select new OtherPeriodVolumeRef(v.Id, p.Id, p.PeriodName, v.DocumentNumber))
                .ToListAsync(ct)
            : [];

        var serviceIds = periodVolumes.Select(v => v.ServiceId).Distinct().ToList();
        var allServices = await db.Set<Service>().AsNoTracking()
            .Select(s => new { s.Id, s.Code, s.Name })
            .ToDictionaryAsync(s => s.Id, s => (s.Code, s.Name), ct);

        var term = ProductionVolumeDataValidator.ResolveEffectiveContractTerm(rootContract, addenda);
        var scopeContractIds = new HashSet<Guid>(term.EffectiveAddendumIds) { rootContract.Id };
        var allRelatedContractIds = new HashSet<Guid>(addenda.Select(a => a.Id)) { rootContract.Id };

        var rawPriceLists = await db.Set<PriceList>().AsNoTracking()
            .Where(pl => pl.ContractId != null && allRelatedContractIds.Contains(pl.ContractId.Value))
            .ToListAsync(ct);

        var priceListIds = rawPriceLists.Select(pl => pl.Id).ToList();
        var rawPriceLines = priceListIds.Count > 0
            ? await db.Set<PriceListLine>().AsNoTracking()
                .Where(l => priceListIds.Contains(l.PriceListId))
                .Select(l => new { l.PriceListId, l.ServiceId })
                .ToListAsync(ct)
            : [];

        var servicesByPriceList = rawPriceLines
            .GroupBy(l => l.PriceListId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.ServiceId).ToHashSet());

        var priceListEntries = rawPriceLists
            .Where(pl => pl.ContractId == rootContract.Id || scopeContractIds.Contains(pl.ContractId!.Value))
            .Select(pl => new PriceListScopeEntry(
                pl.Id,
                pl.Code,
                pl.Status,
                pl.AddendumId,
                ProductionVolumeDataValidator.UtcDay(pl.EffectiveFrom),
                pl.EffectiveTo.HasValue ? ProductionVolumeDataValidator.UtcDay(pl.EffectiveTo.Value) : null,
                servicesByPriceList.GetValueOrDefault(pl.Id) ?? []))
            .ToList();

        var declaredContractServiceIds = await db.Set<ContractService>().AsNoTracking()
            .Where(cs => scopeContractIds.Contains(cs.ContractId))
            .Select(cs => cs.ServiceId)
            .Distinct()
            .ToListAsync(ct);

        PreviousPeriodTotals? previousTotals = null;
        var prevHeader = await FindPreviousPeriodHeaderAsync(period, ct);
        if (prevHeader is not null)
        {
            var prevGrouped = await db.Set<ProductionVolume>().AsNoTracking()
                .Where(v => v.PeriodId == prevHeader.Value.Id)
                .GroupBy(v => v.ServiceId)
                .Select(g => new { ServiceId = g.Key, Total = g.Sum(x => x.Quantity) })
                .ToDictionaryAsync(x => x.ServiceId, x => x.Total, ct);

            previousTotals = new PreviousPeriodTotals(prevHeader.Value.Id, prevHeader.Value.PeriodName, prevGrouped);
        }

        return new(Data: new ProductionValidationContext(
            period,
            rootContract,
            addenda,
            periodVolumes,
            allServices,
            otherContractVolumes,
            priceListEntries,
            new HashSet<Guid>(declaredContractServiceIds),
            previousTotals,
            thresholdPercent,
            ProductionVolumeDataValidator.UtcDay(now),
            now));
    }

    private static ProductionValidationResult BuildValidationResult(
        ProductionPeriod period,
        Contract rootContract,
        EffectiveContractTermInfo term,
        int totalVolumeRows,
        decimal thresholdPercent,
        Guid? previousPeriodId,
        string? previousPeriodName,
        bool hasValidated,
        bool isStale,
        DateTimeOffset? lastValidatedAt,
        List<ProductionWarningItem> warnings)
    {
        var isEmpty = totalVolumeRows == 0;
        var openCount = warnings.Count(w => w.Status == ProductionWarningStatuses.Open);
        var ackCount = warnings.Count(w => w.Status == ProductionWarningStatuses.Acknowledged);

        string summary;
        if (isEmpty)
        {
            summary = "Kỳ sản lượng chưa có dữ liệu sản lượng để kiểm tra.";
        }
        else if (!hasValidated)
        {
            summary = "Kỳ sản lượng chưa được chạy kiểm tra tính hợp lệ số liệu.";
        }
        else if (warnings.Count == 0)
        {
            summary = isStale
                ? "Lần kiểm tra trước không có cảnh báo, nhưng dữ liệu sản lượng vừa thay đổi. Vui lòng chạy kiểm tra lại."
                : $"Dữ liệu sản lượng hợp lệ ({totalVolumeRows} dòng), không phát sinh cảnh báo nào.";
        }
        else if (openCount == 0)
        {
            summary = $"Đã xác nhận toàn bộ {warnings.Count} cảnh báo trên kỳ sản lượng này.";
        }
        else
        {
            summary = $"Phát hiện {warnings.Count} cảnh báo ({openCount} chờ xử lý, {ackCount} đã xác nhận). Vui lòng kiểm tra trước khi chốt đối soát.";
        }

        return new ProductionValidationResult(
            PeriodId: period.Id,
            PeriodName: period.PeriodName,
            PeriodStart: ProductionVolumeDataValidator.FormatIsoDate(period.PeriodStart),
            PeriodEnd: ProductionVolumeDataValidator.FormatIsoDate(period.PeriodEnd),
            ContractId: rootContract.Id,
            ContractCode: rootContract.Code,
            EffectiveContractStart: ProductionVolumeDataValidator.FormatIsoDate(term.Start),
            EffectiveContractEnd: ProductionVolumeDataValidator.FormatIsoDate(term.End),
            ActiveAddendumCodes: term.EffectiveAddendumCodes,
            IsLocked: period.IsLocked,
            IsEmpty: isEmpty,
            HasValidated: hasValidated,
            IsStale: isStale,
            LastValidatedAt: lastValidatedAt,
            TotalVolumeRows: totalVolumeRows,
            AbnormalThresholdPercent: thresholdPercent,
            PreviousPeriodId: previousPeriodId,
            PreviousPeriodName: previousPeriodName,
            TotalWarnings: warnings.Count,
            OpenWarnings: openCount,
            AcknowledgedWarnings: ackCount,
            SummaryMessage: summary,
            Warnings: warnings);
    }

    private async Task<(Guid Id, string PeriodName)?> FindPreviousPeriodHeaderAsync(
        ProductionPeriod period,
        CancellationToken ct)
    {
        var row = await db.Set<ProductionPeriod>().AsNoTracking()
            .Where(p => p.ContractId == period.ContractId
                && p.Id != period.Id
                && p.PeriodEnd < period.PeriodStart)
            .OrderByDescending(p => p.PeriodEnd)
            .ThenByDescending(p => p.PeriodStart)
            .Select(p => new { p.Id, p.PeriodName })
            .FirstOrDefaultAsync(ct);

        return row is null ? null : (row.Id, row.PeriodName);
    }

    private Task<DateTimeOffset?> FindLastValidatedAtAsync(Guid periodId, CancellationToken ct) =>
        db.Set<SystemAuditLog>().AsNoTracking()
            .Where(a => a.EntityType == nameof(ProductionPeriod)
                && a.EntityId == periodId
                && a.Action == "ValidateProductionPeriod")
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => (DateTimeOffset?)a.CreatedAt)
            .FirstOrDefaultAsync(ct);

    internal static List<ProductionWarningItem> ParseStoredWarnings(string? rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson) || rawJson.Trim() == "[]")
        {
            return [];
        }

        try
        {
            if (JsonNode.Parse(rawJson) is not JsonArray array || array.Count == 0)
            {
                return [];
            }

            var items = new List<ProductionWarningItem>(array.Count);
            foreach (var element in array)
            {
                // Bỏ qua các chuỗi ghi chú đơn giản từ dữ liệu seed cũ (OperationsDevSeed).
                if (element is not JsonObject obj || obj["warningType"] is null)
                {
                    continue;
                }

                var parsed = obj.Deserialize<ProductionWarningItem>(WebJson);
                if (parsed is not null && parsed.Id != Guid.Empty)
                {
                    items.Add(parsed);
                }
            }

            return items;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private decimal ResolveConfiguredThresholdPercent()
    {
        var raw = configuration[ProductionValidationRules.AbnormalThresholdConfigKey];
        return decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) && parsed > 0m
            ? parsed
            : ProductionValidationRules.DefaultAbnormalThresholdPercent;
    }

    private bool HasValidationWritePermission() =>
        currentUser.HasPermission(Permissions.VolumeImport)
        || currentUser.HasPermission(Permissions.VolumeReconcile);

    private Task<ProductionPeriod?> LockPeriodRowAsync(Guid periodId, CancellationToken ct) =>
        ProductionPeriodConcurrency.LockPeriodForUpdateAsync(db, periodId, ct);

    private static NotFoundObjectResult NotFoundProblem(string title, string detail) =>
        new(new ProblemDetails
        {
            Title = title,
            Detail = detail,
            Status = StatusCodes.Status404NotFound,
        });

    private static ObjectResult ForbiddenProblem(string title, string detail) =>
        new(new ProblemDetails
        {
            Title = title,
            Detail = detail,
            Status = StatusCodes.Status403Forbidden,
        })
        {
            StatusCode = StatusCodes.Status403Forbidden,
        };

    private static ConflictObjectResult ConflictProblem(string title, string detail, string reason)
    {
        var problem = new ProblemDetails
        {
            Title = title,
            Detail = detail,
            Status = StatusCodes.Status409Conflict,
        };
        problem.Extensions["reason"] = reason;
        return new ConflictObjectResult(problem);
    }

    private static BadRequestObjectResult ValidationFailure(Dictionary<string, string[]> errors) =>
        new(new ValidationProblemDetails(errors)
        {
            Title = "Thông tin gửi lên chưa hợp lệ.",
            Status = StatusCodes.Status400BadRequest,
        });
}
