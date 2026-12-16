using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Pricing;

/// <summary>
/// Hằng số định danh dùng chung cho danh mục Dịch vụ và Bảng giá mẫu ở môi trường Development (TASK-102, TASK-82).
/// </summary>
public static class PricingDevSeed
{
    // 10 Đơn vị tính (giữ 4 Id gốc)
    public static readonly Guid ContainerUnitId = Guid.Parse("31000000-0000-0000-0000-000000000001");
    public static readonly Guid TonUnitId = Guid.Parse("31000000-0000-0000-0000-000000000002");
    public static readonly Guid StorageDayUnitId = Guid.Parse("31000000-0000-0000-0000-000000000003");
    public static readonly Guid TripUnitId = Guid.Parse("31000000-0000-0000-0000-000000000004");
    public static readonly Guid Container40UnitId = Guid.Parse("31000000-0000-0000-0000-000000000005");
    public static readonly Guid ReeferDayUnitId = Guid.Parse("31000000-0000-0000-0000-000000000006");
    public static readonly Guid CubicMeterDayUnitId = Guid.Parse("31000000-0000-0000-0000-000000000007");
    public static readonly Guid EquipmentHourUnitId = Guid.Parse("31000000-0000-0000-0000-000000000008");
    public static readonly Guid LiftMoveUnitId = Guid.Parse("31000000-0000-0000-0000-000000000009");
    public static readonly Guid BerthDayUnitId = Guid.Parse("31000000-0000-0000-0000-000000000010");

    // 6 Thuế suất (giữ 2 Id gốc)
    public static readonly Guid Vat8TaxRateId = Guid.Parse("32000000-0000-0000-0000-000000000001");
    public static readonly Guid Vat10TaxRateId = Guid.Parse("32000000-0000-0000-0000-000000000002");
    public static readonly Guid Vat0ExportTaxRateId = Guid.Parse("32000000-0000-0000-0000-000000000003");
    public static readonly Guid Vat5TaxRateId = Guid.Parse("32000000-0000-0000-0000-000000000004");
    public static readonly Guid NonTaxableTaxRateId = Guid.Parse("32000000-0000-0000-0000-000000000005");
    public static readonly Guid BondedPreferentialTaxRateId = Guid.Parse("32000000-0000-0000-0000-000000000006");

    // 14 Dịch vụ (giữ 4 Id gốc, phủ đủ 4 Nhóm dịch vụ, 12 Active + 2 Inactive)
    public static readonly Guid ContainerHandlingServiceId = Guid.Parse("33000000-0000-0000-0000-000000000001");
    public static readonly Guid YardStorageServiceId = Guid.Parse("33000000-0000-0000-0000-000000000002");
    public static readonly Guid RoadTransportServiceId = Guid.Parse("33000000-0000-0000-0000-000000000003");
    public static readonly Guid BulkHandlingServiceId = Guid.Parse("33000000-0000-0000-0000-000000000004");
    public static readonly Guid Container40HandlingServiceId = Guid.Parse("33000000-0000-0000-0000-000000000005");
    public static readonly Guid ReeferStorageServiceId = Guid.Parse("33000000-0000-0000-0000-000000000006");
    public static readonly Guid BondedWarehouseServiceId = Guid.Parse("33000000-0000-0000-0000-000000000007");
    public static readonly Guid BargeTransportServiceId = Guid.Parse("33000000-0000-0000-0000-000000000008");
    public static readonly Guid YardLiftServiceId = Guid.Parse("33000000-0000-0000-0000-000000000009");
    public static readonly Guid StsCraneRentalServiceId = Guid.Parse("33000000-0000-0000-0000-000000000010");
    public static readonly Guid ReachStackerRentalServiceId = Guid.Parse("33000000-0000-0000-0000-000000000011");
    public static readonly Guid ReeferMonitoringServiceId = Guid.Parse("33000000-0000-0000-0000-000000000012");
    public static readonly Guid BerthMooringServiceId = Guid.Parse("33000000-0000-0000-0000-000000000013");
    public static readonly Guid LegacyManualLashingServiceId = Guid.Parse("33000000-0000-0000-0000-000000000014");

    public static readonly Guid[] AllServiceIds =
    [
        ContainerHandlingServiceId,
        YardStorageServiceId,
        RoadTransportServiceId,
        BulkHandlingServiceId,
        Container40HandlingServiceId,
        ReeferStorageServiceId,
        BondedWarehouseServiceId,
        BargeTransportServiceId,
        YardLiftServiceId,
        StsCraneRentalServiceId,
        ReachStackerRentalServiceId,
        ReeferMonitoringServiceId,
        BerthMooringServiceId,
        LegacyManualLashingServiceId,
    ];

    // 16 Bảng giá phủ đủ 8/8 trạng thái (giữ nguyên 2 Id gốc)
    public const string ActivePriceListCode = "BG-2025-0001";
    public static readonly Guid ActivePriceListId = Guid.Parse("34000000-0000-0000-0000-000000000001");

    public const string ApprovedPriceListCode = "BG-2025-0002";
    public static readonly Guid ApprovedPriceListId = Guid.Parse("34000000-0000-0000-0000-000000000002");

    public static readonly Guid ActivePriceList2Id = Guid.Parse("34000000-0000-0000-0000-000000000003");
    public static readonly Guid ActivePriceList3Id = Guid.Parse("34000000-0000-0000-0000-000000000004");
    public static readonly Guid ActivePriceList4Id = Guid.Parse("34000000-0000-0000-0000-000000000005");
    public static readonly Guid ApprovedPriceList2Id = Guid.Parse("34000000-0000-0000-0000-000000000006");
    public static readonly Guid DraftPriceList1Id = Guid.Parse("34000000-0000-0000-0000-000000000007");
    public static readonly Guid DraftPriceList2Id = Guid.Parse("34000000-0000-0000-0000-000000000008");
    public static readonly Guid PendingPriceList1Id = Guid.Parse("34000000-0000-0000-0000-000000000009");
    public static readonly Guid PendingPriceList2Id = Guid.Parse("34000000-0000-0000-0000-000000000010");
    public static readonly Guid RevisionPriceList1Id = Guid.Parse("34000000-0000-0000-0000-000000000011");
    public static readonly Guid RevisionPriceList2Id = Guid.Parse("34000000-0000-0000-0000-000000000012");
    public static readonly Guid RejectedPriceList1Id = Guid.Parse("34000000-0000-0000-0000-000000000013");
    public static readonly Guid RejectedPriceList2Id = Guid.Parse("34000000-0000-0000-0000-000000000014");
    public static readonly Guid SupersededPriceListId = Guid.Parse("34000000-0000-0000-0000-000000000015");
    public static readonly Guid ExpiredPriceListId = Guid.Parse("34000000-0000-0000-0000-000000000016");

    public static readonly Guid[] AllPriceListIds =
    [
        ActivePriceListId,
        ApprovedPriceListId,
        ActivePriceList2Id,
        ActivePriceList3Id,
        ActivePriceList4Id,
        ApprovedPriceList2Id,
        DraftPriceList1Id,
        DraftPriceList2Id,
        PendingPriceList1Id,
        PendingPriceList2Id,
        RevisionPriceList1Id,
        RevisionPriceList2Id,
        RejectedPriceList1Id,
        RejectedPriceList2Id,
        SupersededPriceListId,
        ExpiredPriceListId,
    ];
}

/// <summary>
/// Nạp Đơn vị tính (10), Thuế suất (6) và Dịch vụ (14) cho môi trường Development (TASK-102, TASK-82).
/// Kiểm tra từng bảng bằng <c>AnyAsync()</c>; bỏ qua an toàn có log cảnh báo nếu thiếu bảng cha.
/// </summary>
public sealed class CatalogDevSeed(
    AppDbContext db,
    TimeProvider clock,
    ILogger<CatalogDevSeed> logger) : IDevBusinessSeeder
{
    public int Order => 20;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var createdAt = clock.GetUtcNow().AddDays(-175);

        if (!await db.Set<UnitOfMeasure>().AnyAsync(cancellationToken))
        {
            db.AddRange(
                new UnitOfMeasure { Id = PricingDevSeed.ContainerUnitId, Name = "Container 20ft", Description = "Đơn vị tính theo container tiêu chuẩn 20 feet (TEU)" },
                new UnitOfMeasure { Id = PricingDevSeed.TonUnitId, Name = "Tấn", Description = "Khối lượng hàng rời hoặc hàng bách hóa tính theo tấn" },
                new UnitOfMeasure { Id = PricingDevSeed.StorageDayUnitId, Name = "Container-ngày", Description = "Một container lưu bãi trong một ngày đêm" },
                new UnitOfMeasure { Id = PricingDevSeed.TripUnitId, Name = "Chuyến", Description = "Một chuyến vận chuyển nội bộ cảng - kho ICD" },
                new UnitOfMeasure { Id = PricingDevSeed.Container40UnitId, Name = "Container 40ft", Description = "Đơn vị tính theo container tiêu chuẩn 40 feet (FEU)" },
                new UnitOfMeasure { Id = PricingDevSeed.ReeferDayUnitId, Name = "Container lạnh-ngày", Description = "Một container lạnh cắm điện giám sát nhiệt độ trong một ngày đêm" },
                new UnitOfMeasure { Id = PricingDevSeed.CubicMeterDayUnitId, Name = "m³-ngày", Description = "Thể tích hàng hóa lưu kho ngoại quan tính theo mét khối mỗi ngày" },
                new UnitOfMeasure { Id = PricingDevSeed.EquipmentHourUnitId, Name = "Giờ thiết bị", Description = "Một giờ vận hành thiết bị chuyên dụng (cẩu bờ, xe nâng)" },
                new UnitOfMeasure { Id = PricingDevSeed.LiftMoveUnitId, Name = "Lượt nâng hạ", Description = "Một lượt nâng hoặc hạ container tại bãi cảng" },
                new UnitOfMeasure { Id = PricingDevSeed.BerthDayUnitId, Name = "Ngày neo đậu", Description = "Một ngày tàu neo đậu và sử dụng dịch vụ cầu bến" });
            await db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            logger.LogInformation("Bỏ qua seed bảng units_of_measure vì đã có dữ liệu.");
        }

        if (!await db.Set<TaxRate>().AnyAsync(cancellationToken))
        {
            db.AddRange(
                new TaxRate { Id = PricingDevSeed.Vat8TaxRateId, Name = "VAT 8%", Rate = 0.08m, Description = "Thuế giá trị gia tăng 8% áp dụng cho dịch vụ cảng và logistics", HasBeenUsed = true },
                new TaxRate { Id = PricingDevSeed.Vat10TaxRateId, Name = "VAT 10%", Rate = 0.10m, Description = "Thuế giá trị gia tăng tiêu chuẩn 10%", HasBeenUsed = true },
                new TaxRate { Id = PricingDevSeed.Vat0ExportTaxRateId, Name = "VAT 0% (Xuất khẩu)", Rate = 0.00m, Description = "Thuế suất 0% cho dịch vụ gắn với vận tải quốc tế và hàng xuất khẩu", HasBeenUsed = true },
                new TaxRate { Id = PricingDevSeed.Vat5TaxRateId, Name = "VAT 5%", Rate = 0.05m, Description = "Thuế giá trị gia tăng ưu đãi 5% cho một số nhóm hàng thiết yếu", HasBeenUsed = false },
                new TaxRate { Id = PricingDevSeed.NonTaxableTaxRateId, Name = "Không chịu thuế GTGT", Rate = 0.00m, Description = "Dịch vụ thuộc diện không chịu thuế giá trị gia tăng theo quy định", HasBeenUsed = false },
                new TaxRate { Id = PricingDevSeed.BondedPreferentialTaxRateId, Name = "VAT 8% (Kho ngoại quan)", Rate = 0.08m, Description = "Thuế suất 8% áp dụng cho dịch vụ lưu giữ và bốc xếp tại kho ngoại quan", HasBeenUsed = true });
            await db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            logger.LogInformation("Bỏ qua seed bảng tax_rates vì đã có dữ liệu.");
        }

        if (!await db.Set<Service>().AnyAsync(cancellationToken))
        {
            var existingUnitIds = await db.Set<UnitOfMeasure>().AsNoTracking()
                .Select(u => u.Id)
                .ToHashSetAsync(cancellationToken);
            var existingTaxIds = await db.Set<TaxRate>().AsNoTracking()
                .Select(t => t.Id)
                .ToHashSetAsync(cancellationToken);

            var services = new[]
            {
                new Service { Id = PricingDevSeed.ContainerHandlingServiceId, Code = "DV-BX-01", Name = "Bốc xếp container 20ft tại cầu cảng", ServiceGroupId = CatalogSeed.Groups[2].Id, UnitOfMeasureId = PricingDevSeed.ContainerUnitId, TaxRateId = PricingDevSeed.Vat8TaxRateId, IsMandatoryOnPayment = true, Description = "Nâng hạ, xếp dỡ container 20ft từ tàu xuống bãi cảng hoặc ngược lại", Status = "Active", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.YardStorageServiceId, Code = "DV-LK-01", Name = "Lưu bãi container hàng khô", ServiceGroupId = CatalogSeed.Groups[1].Id, UnitOfMeasureId = PricingDevSeed.StorageDayUnitId, TaxRateId = PricingDevSeed.Vat8TaxRateId, IsMandatoryOnPayment = false, Description = "Lưu giữ container hàng khô tại bãi cảng tính theo ngày", Status = "Active", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.RoadTransportServiceId, Code = "DV-VC-01", Name = "Vận chuyển container tuyến cảng - ICD", ServiceGroupId = CatalogSeed.Groups[0].Id, UnitOfMeasureId = PricingDevSeed.TripUnitId, TaxRateId = PricingDevSeed.Vat10TaxRateId, IsMandatoryOnPayment = false, Description = "Trung chuyển container bằng xe đầu kéo giữa cầu cảng và kho ICD", Status = "Active", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.BulkHandlingServiceId, Code = "DV-BX-02", Name = "Bốc xếp hàng rời tại bến", ServiceGroupId = CatalogSeed.Groups[2].Id, UnitOfMeasureId = PricingDevSeed.TonUnitId, TaxRateId = PricingDevSeed.Vat8TaxRateId, IsMandatoryOnPayment = false, Description = "Xếp dỡ hàng rời từ hầm tàu lên phương tiện vận chuyển tại cầu bến", Status = "Active", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.Container40HandlingServiceId, Code = "DV-BX-03", Name = "Bốc xếp container 40ft tại cầu cảng", ServiceGroupId = CatalogSeed.Groups[2].Id, UnitOfMeasureId = PricingDevSeed.Container40UnitId, TaxRateId = PricingDevSeed.Vat8TaxRateId, IsMandatoryOnPayment = false, Description = "Nâng hạ, xếp dỡ container 40ft hàng khô và hàng lạnh tại cầu cảng", Status = "Active", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.ReeferStorageServiceId, Code = "DV-LK-02", Name = "Lưu bãi & cấp điện container lạnh", ServiceGroupId = CatalogSeed.Groups[1].Id, UnitOfMeasureId = PricingDevSeed.ReeferDayUnitId, TaxRateId = PricingDevSeed.Vat8TaxRateId, IsMandatoryOnPayment = false, Description = "Cắm điện nguồn 3 pha và duy trì dải nhiệt độ yêu cầu cho container lạnh", Status = "Active", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.BondedWarehouseServiceId, Code = "DV-LK-03", Name = "Lưu kho ngoại quan hàng tổng hợp", ServiceGroupId = CatalogSeed.Groups[1].Id, UnitOfMeasureId = PricingDevSeed.CubicMeterDayUnitId, TaxRateId = PricingDevSeed.BondedPreferentialTaxRateId, IsMandatoryOnPayment = false, Description = "Lưu giữ hàng xuất nhập khẩu tại kho ngoại quan có giám sát hải quan", Status = "Active", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.BargeTransportServiceId, Code = "DV-VC-02", Name = "Vận chuyển container bằng sà lan nội địa", ServiceGroupId = CatalogSeed.Groups[0].Id, UnitOfMeasureId = PricingDevSeed.TripUnitId, TaxRateId = PricingDevSeed.Vat0ExportTaxRateId, IsMandatoryOnPayment = false, Description = "Trung chuyển container đường thủy nội địa giữa cảng biển và cảng sông", Status = "Active", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.YardLiftServiceId, Code = "DV-BX-04", Name = "Nâng hạ container giao nhận tại bãi", ServiceGroupId = CatalogSeed.Groups[2].Id, UnitOfMeasureId = PricingDevSeed.LiftMoveUnitId, TaxRateId = PricingDevSeed.Vat8TaxRateId, IsMandatoryOnPayment = false, Description = "Nâng hạ container lên xuống xe đầu kéo của khách hàng tại bãi cảng", Status = "Active", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.StsCraneRentalServiceId, Code = "DV-TB-01", Name = "Thuê giờ vận hành cẩu giàn STS", ServiceGroupId = CatalogSeed.Groups[3].Id, UnitOfMeasureId = PricingDevSeed.EquipmentHourUnitId, TaxRateId = PricingDevSeed.Vat10TaxRateId, IsMandatoryOnPayment = false, Description = "Cho thuê giờ cẩu giàn bờ STS công suất 45 tấn kèm kíp lái", Status = "Active", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.ReachStackerRentalServiceId, Code = "DV-TB-02", Name = "Thuê giờ xe nâng container Reach Stacker", ServiceGroupId = CatalogSeed.Groups[3].Id, UnitOfMeasureId = PricingDevSeed.EquipmentHourUnitId, TaxRateId = PricingDevSeed.Vat10TaxRateId, IsMandatoryOnPayment = false, Description = "Cho thuê xe nâng hàng hạng nặng 45 tấn phục vụ xếp chồng bãi", Status = "Active", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.ReeferMonitoringServiceId, Code = "DV-TB-03", Name = "Giám sát kỹ thuật & bảo trì container lạnh", ServiceGroupId = CatalogSeed.Groups[3].Id, UnitOfMeasureId = PricingDevSeed.ReeferDayUnitId, TaxRateId = PricingDevSeed.Vat8TaxRateId, IsMandatoryOnPayment = false, Description = "Kiểm tra nhiệt độ định kỳ 4 giờ/lần và xử lý sự cố máy lạnh tại bãi", Status = "Active", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.BerthMooringServiceId, Code = "DV-VC-03", Name = "Dịch vụ cầu bến & hỗ trợ neo đậu", ServiceGroupId = CatalogSeed.Groups[0].Id, UnitOfMeasureId = PricingDevSeed.BerthDayUnitId, TaxRateId = PricingDevSeed.Vat0ExportTaxRateId, IsMandatoryOnPayment = false, Description = "Hỗ trợ buộc cởi dây và cung cấp cầu bến neo đậu ngắn hạn (ngừng áp dụng gói cũ)", Status = "Inactive", CreatedAt = createdAt },
                new Service { Id = PricingDevSeed.LegacyManualLashingServiceId, Code = "DV-BX-05", Name = "Chằng buộc thủ công hàng rời (ngừng cung cấp)", ServiceGroupId = CatalogSeed.Groups[2].Id, UnitOfMeasureId = PricingDevSeed.TonUnitId, TaxRateId = PricingDevSeed.Vat8TaxRateId, IsMandatoryOnPayment = false, Description = "Gói dịch vụ chằng buộc thủ công cũ đã thay thế bằng quy trình cơ giới hóa", Status = "Inactive", CreatedAt = createdAt },
            };

            var validServices = new List<Service>();
            var skipped = 0;
            foreach (var service in services)
            {
                if (!existingUnitIds.Contains(service.UnitOfMeasureId) || !existingTaxIds.Contains(service.TaxRateId))
                {
                    skipped++;
                    continue;
                }

                validServices.Add(service);
            }

            if (skipped > 0)
            {
                logger.LogWarning(
                    "Bỏ qua {SkippedCount} bản ghi services vì bảng units_of_measure hoặc tax_rates thiếu bản ghi cha tương ứng.",
                    skipped);
            }

            if (validServices.Count > 0)
            {
                db.AddRange(validServices);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            logger.LogInformation("Bỏ qua seed bảng services vì đã có dữ liệu.");
        }
    }
}

/// <summary>
/// Nạp 16 Bảng giá mẫu phủ đủ 8/8 trạng thái theo ADR 0012 và 44 dòng giá chi tiết (TASK-102, TASK-82).
/// </summary>
public sealed class PriceListDevSeed(
    AppDbContext db,
    IAttachmentStorage storage,
    TimeProvider clock,
    ILogger<PriceListDevSeed> logger) : IDevBusinessSeeder
{
    public int Order => 40;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        DateTimeOffset Day(int offsetDays) => PriceListOperations.UtcDate(today.AddDays(offsetDays));

        var contractsById = await db.Set<Contract>().AsNoTracking()
            .Where(c => ContractDevSeed.AllIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        var serviceUnits = await (
            from s in db.Set<Service>().AsNoTracking()
            join u in db.Set<UnitOfMeasure>().AsNoTracking() on s.UnitOfMeasureId equals u.Id
            select new { s.Id, Unit = u.Name })
            .ToDictionaryAsync(x => x.Id, x => x.Unit, cancellationToken);

        var specs = new PriceListSpec[]
        {
            // 1. Superseded (v1 cũ của Tân Cảng — phải chèn trước nếu bản khác nối PreviousVersionId)
            new(PricingDevSeed.SupersededPriceListId, "BG-2025-0015", ContractDevSeed.ActiveContractId, null, null, 1,
                Day(-120), Day(-61), "Superseded", "Biểu giá phiên bản đầu giai đoạn thử nghiệm đã được thay thế bởi BG-2025-0001.",
                IdentitySeed.Users.MinhAnh.Id, now.AddDays(-122), now.AddDays(-60), Guid.Parse("34000000-0000-0000-0000-000000000115"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000040"), PricingDevSeed.ContainerHandlingServiceId, 1_300_000m, "Đơn giá giai đoạn đầu"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000041"), PricingDevSeed.YardStorageServiceId, 165_000m, "Đơn giá lưu bãi cũ"),
                ]),

            // 2. Active (4 bảng giá đang áp dụng cho 4 Hợp đồng Hiệu lực)
            new(PricingDevSeed.ActivePriceListId, PricingDevSeed.ActivePriceListCode, ContractDevSeed.ActiveContractId, PricingDevSeed.SupersededPriceListId, ContractDevSeed.ActiveAddendumId, 2,
                Day(-90), Day(245), "Active", "Biểu giá dịch vụ tổng hợp áp dụng cho Hợp đồng Hiệu lực của Tân Cảng.",
                IdentitySeed.Users.MinhAnh.Id, now.AddDays(-92), now.AddDays(-90), Guid.Parse("34000000-0000-0000-0000-000000000101"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000001"), PricingDevSeed.ContainerHandlingServiceId, 1_350_000m, "Áp dụng cho container hàng khô tiêu chuẩn 20ft"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000002"), PricingDevSeed.YardStorageServiceId, 180_000m, "Tính từ ngày thứ 4 sau khi dỡ tàu"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000003"), PricingDevSeed.RoadTransportServiceId, 950_000m, "Tuyến cầu cảng Cát Lái - kho ICD nội bộ"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000006"), PricingDevSeed.Container40HandlingServiceId, 2_050_000m, "Bổ sung theo Phụ lục HD-2025-0006-PL01"),
                ]),

            new(PricingDevSeed.ActivePriceList2Id, "BG-2025-0003", ContractDevSeed.ActiveContract2Id, null, null, 1,
                Day(-95), Day(270), "Active", "Biểu giá xếp dỡ và vận chuyển tuyến Hải Phòng cho Hải An.",
                IdentitySeed.Users.VanBinh.Id, now.AddDays(-97), now.AddDays(-95), Guid.Parse("34000000-0000-0000-0000-000000000103"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000007"), PricingDevSeed.ContainerHandlingServiceId, 1_280_000m, "Bốc xếp container 20ft tuyến nội địa"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000008"), PricingDevSeed.Container40HandlingServiceId, 1_950_000m, "Bốc xếp container 40ft tuyến nội địa"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000009"), PricingDevSeed.YardStorageServiceId, 170_000m, "Lưu bãi hàng khô khu Hải An"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000010"), PricingDevSeed.RoadTransportServiceId, 880_000m, "Vận chuyển nội bộ khu cảng Đình Vũ"),
                ]),

            new(PricingDevSeed.ActivePriceList3Id, "BG-2025-0004", ContractDevSeed.ActiveContract3Id, null, null, 1,
                Day(-80), Day(285), "Active", "Biểu giá container lạnh và thuê giờ cẩu bờ STS cho Gemadept.",
                IdentitySeed.Users.MinhAnh.Id, now.AddDays(-82), now.AddDays(-80), Guid.Parse("34000000-0000-0000-0000-000000000104"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000011"), PricingDevSeed.Container40HandlingServiceId, 2_100_000m, "Xếp dỡ container lạnh 40ft"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000012"), PricingDevSeed.ReeferStorageServiceId, 420_000m, "Lưu bãi và cấp nguồn điện 3 pha"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000013"), PricingDevSeed.StsCraneRentalServiceId, 3_600_000m, "Đơn giá giờ cẩu bờ STS có kíp lái"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000014"), PricingDevSeed.ReeferMonitoringServiceId, 120_000m, "Giám sát nhiệt độ định kỳ 4h/lần"),
                ]),

            new(PricingDevSeed.ActivePriceList4Id, "BG-2025-0005", ContractDevSeed.ActiveContract4Id, null, null, 1,
                Day(-70), Day(295), "Active", "Biểu giá kho ngoại quan và trung chuyển Sotrans.",
                IdentitySeed.Users.MinhAnh.Id, now.AddDays(-72), now.AddDays(-70), Guid.Parse("34000000-0000-0000-0000-000000000105"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000015"), PricingDevSeed.BondedWarehouseServiceId, 65_000m, "Lưu kho ngoại quan hàng tổng hợp"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000016"), PricingDevSeed.YardLiftServiceId, 320_000m, "Nâng hạ giao nhận tại bãi"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000017"), PricingDevSeed.RoadTransportServiceId, 920_000m, "Vận chuyển tuyến cảng - ICD Sotrans"),
                ]),

            // 3. Approved (2 bảng giá đã duyệt chờ tới ngày bắt đầu hiệu lực)
            new(PricingDevSeed.ApprovedPriceListId, PricingDevSeed.ApprovedPriceListCode, ContractDevSeed.ApprovedContractId, null, null, 1,
                Day(30), Day(395), "Approved", "Biểu giá dịch vụ bốc xếp tàu nội địa áp dụng cho Hợp đồng Đã duyệt của Hải An.",
                IdentitySeed.Users.MinhAnh.Id, now.AddDays(-4), now.AddDays(-2), Guid.Parse("34000000-0000-0000-0000-000000000102"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000004"), PricingDevSeed.ContainerHandlingServiceId, 1_280_000m, "Biểu giá ưu đãi theo sản lượng cam kết quý"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000005"), PricingDevSeed.BulkHandlingServiceId, 95_000m, "Đơn giá bốc xếp hàng rời tại cầu bến"),
                ]),

            new(PricingDevSeed.ApprovedPriceList2Id, "BG-2025-0006", ContractDevSeed.ApprovedContract3Id, null, null, 1,
                Day(15), Day(380), "Approved", "Biểu giá kho lạnh và vận tải đa phương thức Transimex chờ hiệu lực.",
                IdentitySeed.Users.VanBinh.Id, now.AddDays(-6), now.AddDays(-3), Guid.Parse("34000000-0000-0000-0000-000000000106"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000018"), PricingDevSeed.Container40HandlingServiceId, 2_000_000m, "Xếp dỡ container 40ft"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000019"), PricingDevSeed.ReeferStorageServiceId, 410_000m, "Lưu bãi container lạnh"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000020"), PricingDevSeed.RoadTransportServiceId, 980_000m, "Vận chuyển về kho lạnh Transimex"),
                ]),

            // 4. Draft (2 bảng giá Nháp)
            new(PricingDevSeed.DraftPriceList1Id, "BG-2025-0007", ContractDevSeed.ActiveContractId, null, null, 1,
                Day(60), Day(240), "Draft", "Bản nháp biểu giá bổ sung dịch vụ nâng hạ bãi cho Tân Cảng.",
                IdentitySeed.Users.MinhAnh.Id, now.AddDays(-1), null, Guid.Parse("34000000-0000-0000-0000-000000000107"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000021"), PricingDevSeed.YardLiftServiceId, 340_000m, "Đề xuất đơn giá nâng hạ bãi"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000022"), PricingDevSeed.ReachStackerRentalServiceId, 1_450_000m, "Đề xuất thuê xe nâng"),
                ]),

            new(PricingDevSeed.DraftPriceList2Id, "BG-2025-0008", ContractDevSeed.ApprovedContract2Id, null, null, 1,
                Day(20), Day(385), "Draft", "Bản nháp biểu giá dịch vụ bãi và vận chuyển cho Viconship.",
                IdentitySeed.Users.MinhAnh.Id, now.AddDays(-2), null, Guid.Parse("34000000-0000-0000-0000-000000000108"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000023"), PricingDevSeed.YardLiftServiceId, 310_000m, "Nâng hạ container bãi"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000024"), PricingDevSeed.YardStorageServiceId, 175_000m, "Lưu bãi hàng khô"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000025"), PricingDevSeed.RoadTransportServiceId, 900_000m, "Vận chuyển nội bộ"),
                ]),

            // 5. PendingApproval (2 bảng giá Chờ Ban Giám đốc duyệt)
            new(PricingDevSeed.PendingPriceList1Id, "BG-2025-0009", ContractDevSeed.ActiveContractId, PricingDevSeed.ActivePriceListId, null, 3,
                Day(246), Day(365), "PendingApproval", "Phiên bản gia hạn biểu giá Tân Cảng đang trình Ban Giám đốc phê duyệt.",
                IdentitySeed.Users.MinhAnh.Id, now.AddDays(-2), now.AddDays(-1), Guid.Parse("34000000-0000-0000-0000-000000000109"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000026"), PricingDevSeed.ContainerHandlingServiceId, 1_390_000m, "Điều chỉnh nhẹ theo chỉ số nhiên liệu"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000027"), PricingDevSeed.YardStorageServiceId, 185_000m, "Đơn giá gia hạn lưu bãi"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000028"), PricingDevSeed.RoadTransportServiceId, 970_000m, "Đơn giá gia hạn vận chuyển"),
                ]),

            new(PricingDevSeed.PendingPriceList2Id, "BG-2025-0010", ContractDevSeed.ActiveContract2Id, null, ContractDevSeed.ApprovedAddendumId, 1,
                Day(10), Day(270), "PendingApproval", "Biểu giá bổ sung xe nâng bãi theo Phụ lục HD-2025-0009-PL01 chờ duyệt.",
                IdentitySeed.Users.VanBinh.Id, now.AddDays(-3), now.AddDays(-2), Guid.Parse("34000000-0000-0000-0000-000000000110"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000029"), PricingDevSeed.ReachStackerRentalServiceId, 1_520_000m, "Thuê giờ xe nâng Reach Stacker"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000030"), PricingDevSeed.YardLiftServiceId, 325_000m, "Nâng hạ container 40ft"),
                ]),

            // 6. RevisionRequested (2 bảng giá Yêu cầu sửa)
            new(PricingDevSeed.RevisionPriceList1Id, "BG-2025-0011", ContractDevSeed.ActiveContract3Id, null, null, 1,
                Day(30), Day(285), "RevisionRequested", "Biểu giá bổ sung xe nâng cho Gemadept đang được yêu cầu rà soát lại đơn giá.",
                IdentitySeed.Users.MinhAnh.Id, now.AddDays(-6), now.AddDays(-4), Guid.Parse("34000000-0000-0000-0000-000000000111"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000031"), PricingDevSeed.ReachStackerRentalServiceId, 1_250_000m, "Cần kiểm tra lại giá sàn"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000032"), PricingDevSeed.YardLiftServiceId, 280_000m, "Cần bổ sung phụ phí ca đêm"),
                ]),

            new(PricingDevSeed.RevisionPriceList2Id, "BG-2025-0012", ContractDevSeed.ActiveContract4Id, null, null, 1,
                Day(25), Day(295), "RevisionRequested", "Biểu giá sà lan nội địa cho Sotrans đang chờ điều chỉnh phụ phí nhiên liệu.",
                IdentitySeed.Users.MinhAnh.Id, now.AddDays(-5), now.AddDays(-3), Guid.Parse("34000000-0000-0000-0000-000000000112"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000033"), PricingDevSeed.BargeTransportServiceId, 1_850_000m, "Tuyến sà lan nội địa"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000034"), PricingDevSeed.ContainerHandlingServiceId, 1_290_000m, "Bốc xếp đầu bến sà lan"),
                ]),

            // 7. Rejected (2 bảng giá Từ chối — được phép sửa và gửi duyệt lại theo ADR 0009)
            new(PricingDevSeed.RejectedPriceList1Id, "BG-2025-0013", ContractDevSeed.ApprovedContractId, null, null, 1,
                Day(30), Day(200), "Rejected", "Biểu giá ưu đãi sâu cho Hải An bị Ban Giám đốc từ chối do thấp hơn biên lợi nhuận.",
                IdentitySeed.Users.VanBinh.Id, now.AddDays(-11), now.AddDays(-9), Guid.Parse("34000000-0000-0000-0000-000000000113"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000035"), PricingDevSeed.ContainerHandlingServiceId, 1_050_000m, "Đơn giá đề xuất thấp hơn mức sàn"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000036"), PricingDevSeed.YardStorageServiceId, 130_000m, "Chiết khấu lưu bãi vượt khung"),
                ]),

            new(PricingDevSeed.RejectedPriceList2Id, "BG-2025-0014", ContractDevSeed.ApprovedContract2Id, null, null, 1,
                Day(20), Day(220), "Rejected", "Biểu giá trọn gói Viconship bị từ chối vì chưa tách riêng phụ phí vận chuyển.",
                IdentitySeed.Users.MinhAnh.Id, now.AddDays(-10), now.AddDays(-8), Guid.Parse("34000000-0000-0000-0000-000000000114"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000037"), PricingDevSeed.RoadTransportServiceId, 750_000m, "Chưa tách phí cầu đường"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000038"), PricingDevSeed.YardLiftServiceId, 260_000m, "Mức giá dưới định mức"),
                ]),

            // 8. Expired (1 bảng giá Hết hiệu lực gắn Hợp đồng Hết hạn năm trước)
            new(PricingDevSeed.ExpiredPriceListId, "BG-2025-0016", ContractDevSeed.ExpiredContractId, null, null, 1,
                Day(-400), Day(-35), "Expired", "Biểu giá năm trước của Tân Cảng đã hết hiệu lực cùng Hợp đồng HD-2025-0007.",
                IdentitySeed.Users.MinhAnh.Id, now.AddDays(-402), now.AddDays(-35), Guid.Parse("34000000-0000-0000-0000-000000000116"),
                [
                    (Guid.Parse("35000000-0000-0000-0000-000000000042"), PricingDevSeed.ContainerHandlingServiceId, 1_250_000m, "Đơn giá bốc xếp năm trước"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000043"), PricingDevSeed.YardStorageServiceId, 160_000m, "Đơn giá lưu bãi năm trước"),
                    (Guid.Parse("35000000-0000-0000-0000-000000000044"), PricingDevSeed.RoadTransportServiceId, 890_000m, "Đơn giá vận chuyển năm trước"),
                ]),
        };

        var insertedPriceListIds = new HashSet<Guid>();

        if (!await db.Set<PriceList>().AnyAsync(cancellationToken))
        {
            var skippedPriceLists = 0;
            // Chèn theo thứ tự: bản không có PreviousVersionId trước, bản nối PreviousVersionId sau
            var orderedSpecs = specs
                .OrderBy(s => s.PreviousVersionId is null ? 0 : (s.PreviousVersionId == PricingDevSeed.SupersededPriceListId ? 1 : 2))
                .ToList();

            foreach (var spec in orderedSpecs)
            {
                if (!contractsById.TryGetValue(spec.ContractId, out var contract))
                {
                    skippedPriceLists++;
                    continue;
                }

                if (spec.PreviousVersionId is { } prevId && !insertedPriceListIds.Contains(prevId))
                {
                    skippedPriceLists++;
                    continue;
                }

                var addendumId = spec.AddendumId is { } addId && contractsById.ContainsKey(addId)
                    ? spec.AddendumId
                    : null;

                var attachments = await DevSeedAttachment.CreatePdfJsonAsync(
                    storage,
                    clock,
                    spec.AttachmentId,
                    $"bang-gia-{spec.Code.ToLowerInvariant()}.pdf",
                    $"Bang gia dich vu {spec.Code}",
                    spec.CreatedBy,
                    spec.CreatedAt,
                    cancellationToken);

                db.Add(new PriceList
                {
                    Id = spec.Id,
                    Code = spec.Code,
                    CustomerId = contract.CustomerId,
                    ContractId = contract.Id,
                    AddendumId = addendumId,
                    ServiceGroupId = null,
                    DocumentTypeId = DocumentTypeSeed.PriceList.Id,
                    VersionNumber = spec.VersionNumber,
                    PreviousVersionId = spec.PreviousVersionId,
                    EffectiveFrom = spec.EffectiveFrom,
                    EffectiveTo = spec.EffectiveTo,
                    Status = spec.Status,
                    Note = spec.Note,
                    Attachments = attachments,
                    CreatedBy = spec.CreatedBy,
                    CreatedAt = spec.CreatedAt,
                    UpdatedAt = spec.UpdatedAt,
                });
                insertedPriceListIds.Add(spec.Id);
            }

            if (skippedPriceLists > 0)
            {
                logger.LogWarning(
                    "Bỏ qua {SkippedCount} bản ghi price_lists vì thiếu Hợp đồng mẫu tương ứng trong bảng contracts.",
                    skippedPriceLists);
            }

            if (insertedPriceListIds.Count > 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            logger.LogInformation("Bỏ qua seed bảng price_lists vì đã có dữ liệu.");
            insertedPriceListIds = await db.Set<PriceList>().AsNoTracking()
                .Where(p => PricingDevSeed.AllPriceListIds.Contains(p.Id))
                .Select(p => p.Id)
                .ToHashSetAsync(cancellationToken);
        }

        if (!await db.Set<PriceListLine>().AnyAsync(cancellationToken))
        {
            var lines = new List<PriceListLine>();
            var skippedLines = 0;

            foreach (var spec in specs)
            {
                if (!insertedPriceListIds.Contains(spec.Id))
                {
                    skippedLines += spec.Lines.Length;
                    continue;
                }

                foreach (var (lineId, serviceId, unitPrice, note) in spec.Lines)
                {
                    if (!serviceUnits.TryGetValue(serviceId, out var unit))
                    {
                        skippedLines++;
                        continue;
                    }

                    lines.Add(new PriceListLine
                    {
                        Id = lineId,
                        PriceListId = spec.Id,
                        ServiceId = serviceId,
                        Unit = unit,
                        UnitPrice = unitPrice,
                        Note = note,
                    });
                }
            }

            if (skippedLines > 0)
            {
                logger.LogWarning(
                    "Bỏ qua {SkippedCount} bản ghi price_list_lines vì thiếu Bảng giá hoặc Dịch vụ mẫu tương ứng.",
                    skippedLines);
            }

            if (lines.Count > 0)
            {
                db.AddRange(lines);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            logger.LogInformation("Bỏ qua seed bảng price_list_lines vì đã có dữ liệu.");
        }
    }

    private sealed record PriceListSpec(
        Guid Id,
        string Code,
        Guid ContractId,
        Guid? PreviousVersionId,
        Guid? AddendumId,
        int VersionNumber,
        DateTimeOffset EffectiveFrom,
        DateTimeOffset EffectiveTo,
        string Status,
        string Note,
        Guid CreatedBy,
        DateTimeOffset CreatedAt,
        DateTimeOffset? UpdatedAt,
        Guid AttachmentId,
        (Guid LineId, Guid ServiceId, decimal UnitPrice, string Note)[] Lines);
}
