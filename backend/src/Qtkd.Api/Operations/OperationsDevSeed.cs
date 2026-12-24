using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Operations;

/// <summary>
/// Nạp 12 Kỳ sản lượng (<see cref="ProductionPeriod"/>) và 42 dòng Sản lượng thực hiện (<see cref="ProductionVolume"/>)
/// cho 4 Hợp đồng Hiệu lực ở môi trường Development (TASK-82, TASK-89).
/// </summary>
public sealed class OperationsDevSeed(
    AppDbContext db,
    TimeProvider clock,
    ILogger<OperationsDevSeed> logger) : IDevBusinessSeeder
{
    public static readonly Guid TanCangPeriod1Id = Guid.Parse("61000000-0000-0000-0000-000000000001");
    public static readonly Guid TanCangPeriod2Id = Guid.Parse("61000000-0000-0000-0000-000000000002");
    public static readonly Guid TanCangPeriod3Id = Guid.Parse("61000000-0000-0000-0000-000000000003");
    public static readonly Guid HaiAnPeriod1Id = Guid.Parse("61000000-0000-0000-0000-000000000004");
    public static readonly Guid HaiAnPeriod2Id = Guid.Parse("61000000-0000-0000-0000-000000000005");
    public static readonly Guid HaiAnPeriod3Id = Guid.Parse("61000000-0000-0000-0000-000000000006");
    public static readonly Guid GemadeptPeriod1Id = Guid.Parse("61000000-0000-0000-0000-000000000007");
    public static readonly Guid GemadeptPeriod2Id = Guid.Parse("61000000-0000-0000-0000-000000000008");
    public static readonly Guid SotransPeriod1Id = Guid.Parse("61000000-0000-0000-0000-000000000009");
    public static readonly Guid SotransPeriod2Id = Guid.Parse("61000000-0000-0000-0000-000000000010");
    public static readonly Guid GemadeptPeriod3ReadyId = Guid.Parse("61000000-0000-0000-0000-000000000011");
    public static readonly Guid SotransPeriod3Id = Guid.Parse("61000000-0000-0000-0000-000000000012");

    public static readonly Guid[] AllPeriodIds =
    [
        TanCangPeriod1Id,
        TanCangPeriod2Id,
        TanCangPeriod3Id,
        HaiAnPeriod1Id,
        HaiAnPeriod2Id,
        HaiAnPeriod3Id,
        GemadeptPeriod1Id,
        GemadeptPeriod2Id,
        SotransPeriod1Id,
        SotransPeriod2Id,
        GemadeptPeriod3ReadyId,
        SotransPeriod3Id,
    ];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public int Order => 70;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        DateTimeOffset Day(int offsetDays) => new(today.AddDays(offsetDays).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var insertedPeriodIds = new HashSet<Guid>();

        if (!await db.Set<ProductionPeriod>().AnyAsync(cancellationToken))
        {
            var existingContractIds = await db.Set<Contract>().AsNoTracking()
                .Where(c => ContractDevSeed.AllIds.Contains(c.Id))
                .Select(c => c.Id)
                .ToHashSetAsync(cancellationToken);

            var periodSpecs = new (
                Guid Id,
                Guid ContractId,
                string Name,
                DateTimeOffset Start,
                DateTimeOffset End,
                bool IsLocked,
                Guid? LockedBy,
                DateTimeOffset? LockedAt,
                string ReconciliationStatus,
                object[] LogEntries)[]
            {
                // Tân Cảng (HD-2025-0006): 3 kỳ (2 đã khóa có BTT + 1 đang mở)
                (TanCangPeriod1Id, ContractDevSeed.ActiveContractId, "Kỳ sản lượng T-2 (Tân Cảng)", Day(-90), Day(-61), true, IdentitySeed.Users.MinhHoang.Id, Day(-59), "Agreed",
                    [new { at = Day(-59), by = "Vũ Minh Hoàng", action = "Khóa kỳ và xác nhận đối soát hoàn tất với Tân Cảng." }]),
                (TanCangPeriod2Id, ContractDevSeed.ActiveContractId, "Kỳ sản lượng T-1 (Tân Cảng)", Day(-60), Day(-31), true, IdentitySeed.Users.MinhHoang.Id, Day(-29), "Agreed",
                    [new { at = Day(-29), by = "Vũ Minh Hoàng", action = "Khóa kỳ sản lượng T-1, chuyển Kế toán lập Bảng thanh toán." }]),
                (TanCangPeriod3Id, ContractDevSeed.ActiveContractId, "Kỳ sản lượng hiện tại T0 (Tân Cảng)", Day(-30), Day(0), false, null, null, "PendingReconciliation",
                    [new { at = Day(-5), by = "Vũ Minh Hoàng", action = "Đang tổng hợp chứng từ cuối kỳ trước khi gửi đối soát." }]),

                // Hải An (HD-2025-0009): 3 kỳ (2 đã khóa + 1 đang mở có chênh lệch đối soát)
                (HaiAnPeriod1Id, ContractDevSeed.ActiveContract2Id, "Kỳ sản lượng T-2 (Hải An)", Day(-90), Day(-61), true, IdentitySeed.Users.MinhHoang.Id, Day(-58), "Agreed",
                    [new { at = Day(-58), by = "Vũ Minh Hoàng", action = "Hai bên đã chốt sản lượng tuyến Hải Phòng." }]),
                (HaiAnPeriod2Id, ContractDevSeed.ActiveContract2Id, "Kỳ sản lượng T-1 (Hải An)", Day(-60), Day(-31), true, IdentitySeed.Users.MinhHoang.Id, Day(-28), "Agreed",
                    [new { at = Day(-28), by = "Vũ Minh Hoàng", action = "Hoàn tất khóa kỳ sản lượng T-1 Hải An." }]),
                (HaiAnPeriod3Id, ContractDevSeed.ActiveContract2Id, "Kỳ sản lượng hiện tại T0 (Hải An)", Day(-30), Day(0), false, null, null, "Disputed",
                    [new { at = Day(-2), by = "Phạm Thu Thủy (Hải An)", action = "Đề nghị kiểm tra lại số lượt vận chuyển ngày T-6 trên vận đơn BL-HA-2025-09." }]),

                // Gemadept (HD-2025-0010): 3 kỳ (2 đã khóa, trong đó 1 sẵn sàng lập mới BTT + 1 đang mở)
                // Kỳ T-2 bắt đầu từ Day(-80) để nằm trong hiệu lực Hợp đồng và Bảng giá, không giao kỳ khác.
                (GemadeptPeriod3ReadyId, ContractDevSeed.ActiveContract3Id, "Kỳ sản lượng T-2 (Gemadept)", Day(-80), Day(-61), true, IdentitySeed.Users.MinhHoang.Id, Day(-59), "Agreed",
                    [new { at = Day(-59), by = "Vũ Minh Hoàng", action = "Khách hàng đã đồng ý bảng kê và đã khóa kỳ, sẵn sàng lập Bảng thanh toán." }]),
                (GemadeptPeriod1Id, ContractDevSeed.ActiveContract3Id, "Kỳ sản lượng T-1 (Gemadept)", Day(-60), Day(-31), true, IdentitySeed.Users.MinhHoang.Id, Day(-29), "Agreed",
                    [new { at = Day(-29), by = "Vũ Minh Hoàng", action = "Xác nhận giờ cẩu STS và ngày cắm điện container lạnh." }]),
                (GemadeptPeriod2Id, ContractDevSeed.ActiveContract3Id, "Kỳ sản lượng hiện tại T0 (Gemadept)", Day(-30), Day(0), false, null, null, "PendingReconciliation",
                    [new { at = Day(-3), by = "Vũ Minh Hoàng", action = "Đã cập nhật bảng kê container lạnh tuần 3." }]),

                // Sotrans (HD-2025-0011): 3 kỳ (2 đã khóa + 1 đang mở). Kỳ T-2 bắt đầu từ Day(-70) là ngày Hợp đồng có hiệu lực.
                (SotransPeriod3Id, ContractDevSeed.ActiveContract4Id, "Kỳ sản lượng T-2 (Sotrans)", Day(-70), Day(-61), true, IdentitySeed.Users.MinhHoang.Id, Day(-59), "Agreed",
                    [new { at = Day(-59), by = "Vũ Minh Hoàng", action = "Khách hàng đồng ý bảng kê, khóa kỳ và chuyển Kế toán." }]),
                (SotransPeriod1Id, ContractDevSeed.ActiveContract4Id, "Kỳ sản lượng T-1 (Sotrans)", Day(-60), Day(-31), true, IdentitySeed.Users.MinhHoang.Id, Day(-29), "Agreed",
                    [new { at = Day(-29), by = "Vũ Minh Hoàng", action = "Chốt thể tích lưu kho ngoại quan và lượt nâng hạ bãi." }]),
                (SotransPeriod2Id, ContractDevSeed.ActiveContract4Id, "Kỳ sản lượng hiện tại T0 (Sotrans)", Day(-30), Day(0), false, null, null, "PendingReconciliation",
                    [new { at = Day(-1), by = "Vũ Minh Hoàng", action = "Đang kiểm tra biên bản giao nhận kho ngoại quan." }]),
            };

            var periods = new List<ProductionPeriod>();
            var skipped = 0;
            foreach (var p in periodSpecs)
            {
                if (!existingContractIds.Contains(p.ContractId))
                {
                    skipped++;
                    continue;
                }

                periods.Add(new ProductionPeriod
                {
                    Id = p.Id,
                    ContractId = p.ContractId,
                    PeriodName = p.Name,
                    PeriodStart = p.Start,
                    PeriodEnd = p.End,
                    IsLocked = p.IsLocked,
                    LockedBy = p.LockedBy,
                    LockedAt = p.LockedAt,
                    ReconciliationStatus = p.ReconciliationStatus,
                    StatementVersion = p.ReconciliationStatus is "Agreed" or "Disputed" ? 1 : 0,
                    ReconciliationSentAt = p.ReconciliationStatus is "Agreed" or "Disputed" ? (p.LockedAt?.AddDays(-1) ?? now.AddDays(-3)) : null,
                    ReconciliationLog = JsonSerializer.Serialize(p.LogEntries, JsonOptions),
                    Warnings = p.ReconciliationStatus == "Disputed"
                        ? JsonSerializer.Serialize(new[] { "Có 1 dòng sản lượng đang chờ xác nhận lại số chứng từ với Khách hàng." }, JsonOptions)
                        : "[]",
                    CreatedAt = p.Start,
                    UpdatedAt = p.LockedAt ?? now.AddDays(-1),
                });
                insertedPeriodIds.Add(p.Id);
            }

            if (skipped > 0)
            {
                logger.LogWarning(
                    "Bỏ qua {SkippedCount} bản ghi production_periods vì thiếu Hợp đồng mẫu tương ứng.",
                    skipped);
            }

            if (periods.Count > 0)
            {
                db.AddRange(periods);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            logger.LogInformation("Bỏ qua seed bảng production_periods vì đã có dữ liệu.");
            insertedPeriodIds = await db.Set<ProductionPeriod>().AsNoTracking()
                .Where(p => AllPeriodIds.Contains(p.Id))
                .Select(p => p.Id)
                .ToHashSetAsync(cancellationToken);
        }

        if (!await db.Set<ProductionVolume>().AnyAsync(cancellationToken))
        {
            var serviceUnits = await (
                from s in db.Set<Service>().AsNoTracking()
                join u in db.Set<UnitOfMeasure>().AsNoTracking() on s.UnitOfMeasureId equals u.Id
                select new { s.Id, Unit = u.Name })
                .ToDictionaryAsync(x => x.Id, x => x.Unit, cancellationToken);

            var volumeSpecs = new (
                Guid PeriodId,
                Guid ServiceId,
                int OccurOffsetDays,
                decimal Quantity,
                string DocNo,
                decimal? PrevQty,
                string? AdjustReason)[]
            {
                // Tân Cảng T-2 (4 dòng)
                (TanCangPeriod1Id, PricingDevSeed.ContainerHandlingServiceId, -82, 48m, "BL-TC-2025-0101", null, null),
                (TanCangPeriod1Id, PricingDevSeed.YardStorageServiceId, -75, 220m, "DO-TC-2025-0102", null, null),
                (TanCangPeriod1Id, PricingDevSeed.RoadTransportServiceId, -68, 35m, "VC-TC-2025-0103", null, null),
                (TanCangPeriod1Id, PricingDevSeed.Container40HandlingServiceId, -65, 24m, "BL-TC-2025-0104", null, null),
                // Tân Cảng T-1 (4 dòng)
                (TanCangPeriod2Id, PricingDevSeed.ContainerHandlingServiceId, -54, 62m, "BL-TC-2025-0201", null, null),
                (TanCangPeriod2Id, PricingDevSeed.YardStorageServiceId, -47, 310m, "DO-TC-2025-0202", 295m, "Bổ sung 15 container-ngày lưu bãi theo biên bản xác nhận cổng B"),
                (TanCangPeriod2Id, PricingDevSeed.RoadTransportServiceId, -40, 44m, "VC-TC-2025-0203", null, null),
                (TanCangPeriod2Id, PricingDevSeed.Container40HandlingServiceId, -35, 30m, "BL-TC-2025-0204", null, null),
                // Tân Cảng T0 (4 dòng)
                (TanCangPeriod3Id, PricingDevSeed.ContainerHandlingServiceId, -22, 55m, "BL-TC-2025-0301", null, null),
                (TanCangPeriod3Id, PricingDevSeed.YardStorageServiceId, -16, 260m, "DO-TC-2025-0302", null, null),
                (TanCangPeriod3Id, PricingDevSeed.RoadTransportServiceId, -10, 38m, "VC-TC-2025-0303", 40m, "Điều chỉnh giảm 2 chuyến hủy do kẹt cổng ICD"),
                (TanCangPeriod3Id, PricingDevSeed.Container40HandlingServiceId, -5, 28m, "BL-TC-2025-0304", null, null),

                // Hải An T-2 (4 dòng)
                (HaiAnPeriod1Id, PricingDevSeed.ContainerHandlingServiceId, -84, 42m, "BL-HA-2025-0101", null, null),
                (HaiAnPeriod1Id, PricingDevSeed.Container40HandlingServiceId, -78, 26m, "BL-HA-2025-0102", null, null),
                (HaiAnPeriod1Id, PricingDevSeed.YardStorageServiceId, -71, 190m, "DO-HA-2025-0103", null, null),
                (HaiAnPeriod1Id, PricingDevSeed.RoadTransportServiceId, -64, 30m, "VC-HA-2025-0104", null, null),
                // Hải An T-1 (4 dòng)
                (HaiAnPeriod2Id, PricingDevSeed.ContainerHandlingServiceId, -53, 50m, "BL-HA-2025-0201", null, null),
                (HaiAnPeriod2Id, PricingDevSeed.Container40HandlingServiceId, -46, 32m, "BL-HA-2025-0202", null, null),
                (HaiAnPeriod2Id, PricingDevSeed.YardStorageServiceId, -39, 240m, "DO-HA-2025-0203", null, null),
                (HaiAnPeriod2Id, PricingDevSeed.RoadTransportServiceId, -34, 36m, "VC-HA-2025-0204", null, null),
                // Hải An T0 (4 dòng)
                (HaiAnPeriod3Id, PricingDevSeed.ContainerHandlingServiceId, -21, 46m, "BL-HA-2025-0301", null, null),
                (HaiAnPeriod3Id, PricingDevSeed.Container40HandlingServiceId, -15, 29m, "BL-HA-2025-0302", null, null),
                (HaiAnPeriod3Id, PricingDevSeed.YardStorageServiceId, -11, 210m, "DO-HA-2025-0303", null, null),
                (HaiAnPeriod3Id, PricingDevSeed.RoadTransportServiceId, -6, 33m, "BL-HA-2025-0304", 35m, "Điều chỉnh theo đối chiếu phiếu cân xe đầu kéo"),

                // Gemadept T-1 (4 dòng)
                (GemadeptPeriod1Id, PricingDevSeed.Container40HandlingServiceId, -52, 40m, "BL-GMD-2025-0101", null, null),
                (GemadeptPeriod1Id, PricingDevSeed.ReeferStorageServiceId, -45, 180m, "RF-GMD-2025-0102", null, null),
                (GemadeptPeriod1Id, PricingDevSeed.StsCraneRentalServiceId, -38, 22m, "TB-GMD-2025-0103", null, null),
                (GemadeptPeriod1Id, PricingDevSeed.ReeferMonitoringServiceId, -33, 180m, "GS-GMD-2025-0104", null, null),
                // Gemadept T0 (4 dòng)
                (GemadeptPeriod2Id, PricingDevSeed.Container40HandlingServiceId, -20, 45m, "BL-GMD-2025-0201", null, null),
                (GemadeptPeriod2Id, PricingDevSeed.ReeferStorageServiceId, -14, 210m, "RF-GMD-2025-0202", null, null),
                (GemadeptPeriod2Id, PricingDevSeed.StsCraneRentalServiceId, -9, 26m, "TB-GMD-2025-0203", null, null),
                (GemadeptPeriod2Id, PricingDevSeed.ReeferMonitoringServiceId, -4, 210m, "GS-GMD-2025-0204", null, null),

                // Sotrans T-1 (2 dòng + 2 dòng = 4 dòng)
                (SotransPeriod1Id, PricingDevSeed.BondedWarehouseServiceId, -50, 1450m, "KNQ-ST-2025-0101", null, null),
                (SotransPeriod1Id, PricingDevSeed.YardLiftServiceId, -42, 95m, "NH-ST-2025-0102", null, null),
                // Sotrans T0 (2 dòng)
                (SotransPeriod2Id, PricingDevSeed.BondedWarehouseServiceId, -18, 1620m, "KNQ-ST-2025-0201", null, null),
                (SotransPeriod2Id, PricingDevSeed.RoadTransportServiceId, -8, 42m, "VC-ST-2025-0202", null, null),

                // Gemadept T-2 (4 dòng, sẵn sàng lập mới Bảng thanh toán ở UC-38)
                (GemadeptPeriod3ReadyId, PricingDevSeed.Container40HandlingServiceId, -76, 30m, "BL-GMD-2025-0001", null, null),
                (GemadeptPeriod3ReadyId, PricingDevSeed.ReeferStorageServiceId, -72, 150m, "RF-GMD-2025-0002", null, null),
                (GemadeptPeriod3ReadyId, PricingDevSeed.StsCraneRentalServiceId, -68, 16m, "TB-GMD-2025-0003", null, null),
                (GemadeptPeriod3ReadyId, PricingDevSeed.ReeferMonitoringServiceId, -64, 150m, "GS-GMD-2025-0004", null, null),

                // Sotrans T-2 (2 dòng)
                (SotransPeriod3Id, PricingDevSeed.BondedWarehouseServiceId, -68, 480m, "KNQ-ST-2025-0001", null, null),
                (SotransPeriod3Id, PricingDevSeed.YardLiftServiceId, -64, 30m, "NH-ST-2025-0002", null, null),
            };

            var volumes = new List<ProductionVolume>();
            var skipped = 0;
            var seq = 1;
            foreach (var v in volumeSpecs)
            {
                if (!insertedPeriodIds.Contains(v.PeriodId) || !serviceUnits.TryGetValue(v.ServiceId, out var unit))
                {
                    skipped++;
                    continue;
                }

                var occurDate = Day(v.OccurOffsetDays);
                volumes.Add(new ProductionVolume
                {
                    Id = Guid.Parse($"62000000-0000-0000-0000-{seq++:000000000000}"),
                    PeriodId = v.PeriodId,
                    ServiceId = v.ServiceId,
                    OccurrenceDate = occurDate,
                    Quantity = v.Quantity,
                    Unit = unit,
                    DocumentNumber = v.DocNo,
                    DocumentDate = occurDate,
                    PreviousQuantity = v.PrevQty,
                    AdjustmentReason = v.AdjustReason,
                    AdjustedBy = v.PrevQty is not null ? IdentitySeed.Users.MinhHoang.Id : null,
                    AdjustedAt = v.PrevQty is not null ? occurDate.AddDays(1) : null,
                    CreatedBy = IdentitySeed.Users.MinhHoang.Id,
                    CreatedAt = occurDate.AddHours(2),
                });
            }

            if (skipped > 0)
            {
                logger.LogWarning(
                    "Bỏ qua {SkippedCount} bản ghi production_volumes vì thiếu Kỳ sản lượng hoặc Dịch vụ mẫu tương ứng.",
                    skipped);
            }

            if (volumes.Count > 0)
            {
                db.AddRange(volumes);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            logger.LogInformation("Bỏ qua seed bảng production_volumes vì đã có dữ liệu.");
        }
    }
}
