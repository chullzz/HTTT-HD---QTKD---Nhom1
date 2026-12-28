using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Operations;

/// <summary>
/// Khóa dòng dùng chung cho Kỳ sản lượng (TASK-98, PB-39, UC-33, UC-34, UC-36, UC-37):
/// mọi thao tác ghi vào kỳ (khóa kỳ, ghi nhận, import, đối soát, Cổng khách hàng) khóa <c>production_periods</c>
/// bằng <c>SELECT ... FOR UPDATE</c> nên chạy tuần tự trên cùng một kỳ.
/// Thực thể đang được EF ChangeTracker giữ bị tách trước khi truy vấn để EF nạp lại đúng trạng thái sau khi chờ khóa.
/// </summary>
public static class ProductionPeriodConcurrency
{
    public static async Task<ProductionPeriod?> LockPeriodForUpdateAsync(
        AppDbContext db,
        Guid periodId,
        CancellationToken ct)
    {
        db.DetachTracked<ProductionPeriod>(p => p.Id == periodId);

        return await db.Set<ProductionPeriod>()
            .FromSqlInterpolated($"SELECT * FROM production_periods WHERE id = {periodId} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
    }

    public static async Task<ProductionVolume?> LockVolumeForUpdateAsync(
        AppDbContext db,
        Guid volumeId,
        CancellationToken ct)
    {
        db.DetachTracked<ProductionVolume>(v => v.Id == volumeId);

        return await db.Set<ProductionVolume>()
            .FromSqlInterpolated($"SELECT * FROM production_volumes WHERE id = {volumeId} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
    }

    /// <summary>
    /// Khóa advisory theo Hợp đồng rồi khóa các kỳ giao với khoảng ngày, để hai request đồng thời
    /// không tạo ra hai kỳ trùng hoặc chồng lấn.
    /// </summary>
    public static async Task<List<ProductionPeriod>> LockContractPeriodsForUpdateAsync(
        AppDbContext db,
        Guid contractId,
        DateTimeOffset start,
        DateTimeOffset end,
        CancellationToken ct)
    {
        var lockKey = $"production-period:{contractId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
            ct);

        db.DetachTracked<ProductionPeriod>(p => p.ContractId == contractId && p.PeriodStart <= end && p.PeriodEnd >= start);

        return await db.Set<ProductionPeriod>()
            .FromSqlInterpolated(
                $"SELECT * FROM production_periods WHERE contract_id = {contractId} AND period_start <= {end} AND period_end >= {start} FOR UPDATE")
            .ToListAsync(ct);
    }
}
