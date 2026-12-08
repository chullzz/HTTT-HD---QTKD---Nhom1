using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Pricing;

/// <summary>
/// Hằng số định danh dùng chung cho danh mục Dịch vụ và Bảng giá mẫu ở môi trường Development (TASK-102).
/// Các task mở rộng (TASK-52, TASK-62, TASK-82) tham chiếu trực tiếp các Id này.
/// </summary>
public static class PricingDevSeed
{
    public static readonly Guid ContainerUnitId = Guid.Parse("31000000-0000-0000-0000-000000000001");
    public static readonly Guid TonUnitId = Guid.Parse("31000000-0000-0000-0000-000000000002");
    public static readonly Guid StorageDayUnitId = Guid.Parse("31000000-0000-0000-0000-000000000003");
    public static readonly Guid TripUnitId = Guid.Parse("31000000-0000-0000-0000-000000000004");

    public static readonly Guid Vat8TaxRateId = Guid.Parse("32000000-0000-0000-0000-000000000001");
    public static readonly Guid Vat10TaxRateId = Guid.Parse("32000000-0000-0000-0000-000000000002");

    public static readonly Guid ContainerHandlingServiceId = Guid.Parse("33000000-0000-0000-0000-000000000001");
    public static readonly Guid YardStorageServiceId = Guid.Parse("33000000-0000-0000-0000-000000000002");
    public static readonly Guid RoadTransportServiceId = Guid.Parse("33000000-0000-0000-0000-000000000003");
    public static readonly Guid BulkHandlingServiceId = Guid.Parse("33000000-0000-0000-0000-000000000004");

    /// <summary>Bảng giá đã qua phê duyệt và đang áp dụng trên Hợp đồng Hiệu lực.</summary>
    public const string ActivePriceListCode = "BG-2025-0001";
    public static readonly Guid ActivePriceListId = Guid.Parse("34000000-0000-0000-0000-000000000001");

    /// <summary>Bảng giá đã duyệt, chờ tới ngày bắt đầu hiệu lực trên Hợp đồng Đã duyệt.</summary>
    public const string ApprovedPriceListCode = "BG-2025-0002";
    public static readonly Guid ApprovedPriceListId = Guid.Parse("34000000-0000-0000-0000-000000000002");
}

/// <summary>Nạp Đơn vị tính, Thuế suất và Dịch vụ nền cho Bảng giá mẫu (chạy trước Hợp đồng và Bảng giá).</summary>
public sealed class CatalogDevSeed(AppDbContext db, TimeProvider clock) : IDevBusinessSeeder
{
    public int Order => 20;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var createdAt = clock.GetUtcNow().AddDays(-130);
        var units = new[]
        {
            new UnitOfMeasure { Id = PricingDevSeed.ContainerUnitId, Name = "Container 20ft", Description = "Đơn vị tính theo container tiêu chuẩn 20 feet (TEU)" },
            new UnitOfMeasure { Id = PricingDevSeed.TonUnitId, Name = "Tấn", Description = "Khối lượng hàng rời hoặc hàng bách hóa tính theo tấn" },
            new UnitOfMeasure { Id = PricingDevSeed.StorageDayUnitId, Name = "Container-ngày", Description = "Một container lưu bãi trong một ngày đêm" },
            new UnitOfMeasure { Id = PricingDevSeed.TripUnitId, Name = "Chuyến", Description = "Một chuyến vận chuyển nội bộ cảng - kho ICD" },
        };

        var unitIdsBySeedId = new Dictionary<Guid, Guid>();
        var addedCatalog = false;
        foreach (var unit in units)
        {
            var existing = await db.Set<UnitOfMeasure>()
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == unit.Id || u.Name == unit.Name, cancellationToken);
            if (existing is not null)
            {
                unitIdsBySeedId[unit.Id] = existing.Id;
                continue;
            }

            db.Add(unit);
            unitIdsBySeedId[unit.Id] = unit.Id;
            addedCatalog = true;
        }

        var taxRates = new[]
        {
            new TaxRate { Id = PricingDevSeed.Vat8TaxRateId, Name = "VAT 8%", Rate = 0.08m, Description = "Thuế giá trị gia tăng 8% áp dụng cho dịch vụ cảng và logistics", HasBeenUsed = true },
            new TaxRate { Id = PricingDevSeed.Vat10TaxRateId, Name = "VAT 10%", Rate = 0.10m, Description = "Thuế giá trị gia tăng tiêu chuẩn 10%", HasBeenUsed = true },
        };

        var taxIdsBySeedId = new Dictionary<Guid, Guid>();
        foreach (var tax in taxRates)
        {
            var existing = await db.Set<TaxRate>()
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == tax.Id || t.Name == tax.Name, cancellationToken);
            if (existing is not null)
            {
                taxIdsBySeedId[tax.Id] = existing.Id;
                continue;
            }

            db.Add(tax);
            taxIdsBySeedId[tax.Id] = tax.Id;
            addedCatalog = true;
        }

        if (addedCatalog)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        var services = new[]
        {
            new Service
            {
                Id = PricingDevSeed.ContainerHandlingServiceId,
                Code = "DV-BX-01",
                Name = "Bốc xếp container 20ft tại cầu cảng",
                ServiceGroupId = CatalogSeed.Groups[2].Id, // HANDLING - Bốc xếp
                UnitOfMeasureId = unitIdsBySeedId[PricingDevSeed.ContainerUnitId],
                TaxRateId = taxIdsBySeedId[PricingDevSeed.Vat8TaxRateId],
                IsMandatoryOnPayment = true,
                Description = "Nâng hạ, xếp dỡ container 20ft từ tàu xuống bãi cảng hoặc ngược lại",
                Status = "Active",
                CreatedAt = createdAt,
            },
            new Service
            {
                Id = PricingDevSeed.YardStorageServiceId,
                Code = "DV-LK-01",
                Name = "Lưu bãi container hàng khô",
                ServiceGroupId = CatalogSeed.Groups[1].Id, // STORAGE - Lưu kho
                UnitOfMeasureId = unitIdsBySeedId[PricingDevSeed.StorageDayUnitId],
                TaxRateId = taxIdsBySeedId[PricingDevSeed.Vat8TaxRateId],
                IsMandatoryOnPayment = false,
                Description = "Lưu giữ container hàng khô tại bãi cảng tính theo ngày",
                Status = "Active",
                CreatedAt = createdAt,
            },
            new Service
            {
                Id = PricingDevSeed.RoadTransportServiceId,
                Code = "DV-VC-01",
                Name = "Vận chuyển container tuyến cảng - ICD",
                ServiceGroupId = CatalogSeed.Groups[0].Id, // TRANSPORT - Vận chuyển
                UnitOfMeasureId = unitIdsBySeedId[PricingDevSeed.TripUnitId],
                TaxRateId = taxIdsBySeedId[PricingDevSeed.Vat10TaxRateId],
                IsMandatoryOnPayment = false,
                Description = "Trung chuyển container bằng xe đầu kéo giữa cầu cảng và kho ICD",
                Status = "Active",
                CreatedAt = createdAt,
            },
            new Service
            {
                Id = PricingDevSeed.BulkHandlingServiceId,
                Code = "DV-BX-02",
                Name = "Bốc xếp hàng rời tại bến",
                ServiceGroupId = CatalogSeed.Groups[2].Id, // HANDLING - Bốc xếp
                UnitOfMeasureId = unitIdsBySeedId[PricingDevSeed.TonUnitId],
                TaxRateId = taxIdsBySeedId[PricingDevSeed.Vat8TaxRateId],
                IsMandatoryOnPayment = false,
                Description = "Xếp dỡ hàng rời từ hầm tàu lên phương tiện vận chuyển tại cầu bến",
                Status = "Active",
                CreatedAt = createdAt,
            },
        };

        var addedServices = false;
        foreach (var service in services)
        {
            var exists = await db.Set<Service>().AnyAsync(
                s => s.Id == service.Id || s.Code == service.Code,
                cancellationToken);
            if (exists)
            {
                continue;
            }

            db.Add(service);
            addedServices = true;
        }

        if (addedServices)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}

/// <summary>
/// Nạp Bảng giá đã duyệt cho môi trường Development (TASK-102, ADR 0012):
/// gồm một Bảng giá <c>Active</c> (đã duyệt, đang áp dụng trên Hợp đồng Hiệu lực) và một Bảng giá <c>Approved</c>
/// (đã duyệt, chờ tới ngày bắt đầu hiệu lực trên Hợp đồng Đã duyệt).
/// </summary>
public sealed class PriceListDevSeed(
    AppDbContext db,
    IAttachmentStorage storage,
    TimeProvider clock) : IDevBusinessSeeder
{
    private static readonly Guid ActivePriceListAttachmentId = Guid.Parse("34000000-0000-0000-0000-000000000101");
    private static readonly Guid ApprovedPriceListAttachmentId = Guid.Parse("34000000-0000-0000-0000-000000000102");

    public int Order => 40;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        DateTimeOffset Day(int offsetDays) => PriceListOperations.UtcDate(today.AddDays(offsetDays));

        var serviceUnits = await (
            from s in db.Set<Service>().AsNoTracking()
            join u in db.Set<UnitOfMeasure>().AsNoTracking() on s.UnitOfMeasureId equals u.Id
            select new { s.Id, s.Code, Unit = u.Name })
            .ToListAsync(cancellationToken);

        Guid? FindService(Guid id, string code) =>
            serviceUnits.FirstOrDefault(s => s.Id == id)?.Id
            ?? serviceUnits.FirstOrDefault(s => s.Code == code)?.Id;

        string UnitOf(Guid serviceId) => serviceUnits.Single(s => s.Id == serviceId).Unit;

        var containerService = FindService(PricingDevSeed.ContainerHandlingServiceId, "DV-BX-01");
        var storageService = FindService(PricingDevSeed.YardStorageServiceId, "DV-LK-01");
        var transportService = FindService(PricingDevSeed.RoadTransportServiceId, "DV-VC-01");
        var bulkService = FindService(PricingDevSeed.BulkHandlingServiceId, "DV-BX-02");
        if (containerService is null || storageService is null || transportService is null || bulkService is null)
        {
            return;
        }

        var added = false;

        // 1. Bảng giá đã duyệt và Đang áp dụng (Active) gắn với Hợp đồng Hiệu lực của Tân Cảng
        var activeContract = await db.Set<Contract>()
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == ContractDevSeed.ActiveContractId, cancellationToken);
        var activeExists = await db.Set<PriceList>().AnyAsync(
            p => p.Id == PricingDevSeed.ActivePriceListId || p.Code == PricingDevSeed.ActivePriceListCode,
            cancellationToken);

        if (activeContract is not null && !activeExists)
        {
            var createdAt = now.AddDays(-92);
            var attachments = await DevSeedAttachment.CreatePdfJsonAsync(
                storage,
                clock,
                ActivePriceListAttachmentId,
                "bang-gia-tan-cang-2025.pdf",
                "Bang gia dich vu cang Tan Cang BG-2025-0001",
                IdentitySeed.Users.MinhAnh.Id,
                createdAt,
                cancellationToken);

            db.Add(new PriceList
            {
                Id = PricingDevSeed.ActivePriceListId,
                Code = PricingDevSeed.ActivePriceListCode,
                CustomerId = activeContract.CustomerId,
                ContractId = activeContract.Id,
                ServiceGroupId = null,
                DocumentTypeId = DocumentTypeSeed.PriceList.Id,
                VersionNumber = 1,
                EffectiveFrom = activeContract.EffectiveDate ?? Day(-90),
                EffectiveTo = activeContract.ExpiryDate ?? Day(275),
                Status = "Active",
                Note = "Biểu giá dịch vụ tổng hợp áp dụng cho Hợp đồng Hiệu lực của Tân Cảng.",
                Attachments = attachments,
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = createdAt,
                UpdatedAt = now.AddDays(-90),
            });

            db.AddRange(
                new PriceListLine
                {
                    Id = Guid.Parse("35000000-0000-0000-0000-000000000001"),
                    PriceListId = PricingDevSeed.ActivePriceListId,
                    ServiceId = containerService.Value,
                    Unit = UnitOf(containerService.Value),
                    UnitPrice = 1_350_000m,
                    Note = "Áp dụng cho container hàng khô tiêu chuẩn 20ft",
                },
                new PriceListLine
                {
                    Id = Guid.Parse("35000000-0000-0000-0000-000000000002"),
                    PriceListId = PricingDevSeed.ActivePriceListId,
                    ServiceId = storageService.Value,
                    Unit = UnitOf(storageService.Value),
                    UnitPrice = 180_000m,
                    Note = "Tính từ ngày thứ 4 sau khi dỡ tàu",
                },
                new PriceListLine
                {
                    Id = Guid.Parse("35000000-0000-0000-0000-000000000003"),
                    PriceListId = PricingDevSeed.ActivePriceListId,
                    ServiceId = transportService.Value,
                    Unit = UnitOf(transportService.Value),
                    UnitPrice = 950_000m,
                    Note = "Tuyến cầu cảng Cát Lái - kho ICD nội bộ",
                });
            added = true;
        }

        // 2. Bảng giá Đã duyệt (Approved - chờ tới ngày hiệu lực) gắn với Hợp đồng Đã duyệt của Hải An
        var approvedContract = await db.Set<Contract>()
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == ContractDevSeed.ApprovedContractId, cancellationToken);
        var approvedExists = await db.Set<PriceList>().AnyAsync(
            p => p.Id == PricingDevSeed.ApprovedPriceListId || p.Code == PricingDevSeed.ApprovedPriceListCode,
            cancellationToken);

        if (approvedContract is not null && !approvedExists)
        {
            var createdAt = now.AddDays(-5);
            var attachments = await DevSeedAttachment.CreatePdfJsonAsync(
                storage,
                clock,
                ApprovedPriceListAttachmentId,
                "bang-gia-hai-an-2025.pdf",
                "Bang gia boc xep Hai An BG-2025-0002",
                IdentitySeed.Users.MinhAnh.Id,
                createdAt,
                cancellationToken);

            db.Add(new PriceList
            {
                Id = PricingDevSeed.ApprovedPriceListId,
                Code = PricingDevSeed.ApprovedPriceListCode,
                CustomerId = approvedContract.CustomerId,
                ContractId = approvedContract.Id,
                ServiceGroupId = CatalogSeed.Groups[2].Id, // HANDLING - Bốc xếp
                DocumentTypeId = DocumentTypeSeed.PriceList.Id,
                VersionNumber = 1,
                EffectiveFrom = approvedContract.EffectiveDate ?? Day(30),
                EffectiveTo = approvedContract.ExpiryDate ?? Day(395),
                Status = "Approved",
                Note = "Biểu giá dịch vụ bốc xếp đã được Ban Giám đốc phê duyệt, chờ tới ngày hiệu lực.",
                Attachments = attachments,
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = createdAt,
                UpdatedAt = now.AddDays(-2),
            });

            db.AddRange(
                new PriceListLine
                {
                    Id = Guid.Parse("35000000-0000-0000-0000-000000000004"),
                    PriceListId = PricingDevSeed.ApprovedPriceListId,
                    ServiceId = containerService.Value,
                    Unit = UnitOf(containerService.Value),
                    UnitPrice = 1_400_000m,
                    Note = "Đơn giá bốc xếp container tại cầu bến",
                },
                new PriceListLine
                {
                    Id = Guid.Parse("35000000-0000-0000-0000-000000000005"),
                    PriceListId = PricingDevSeed.ApprovedPriceListId,
                    ServiceId = bulkService.Value,
                    Unit = UnitOf(bulkService.Value),
                    UnitPrice = 95_000m,
                    Note = "Đơn giá bốc xếp hàng rời tại bến",
                });
            added = true;
        }

        if (added)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
