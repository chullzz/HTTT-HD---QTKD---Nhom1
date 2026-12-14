using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Contracts;

/// <summary>
/// Bộ Hợp đồng mẫu ở đủ 8 trạng thái cho môi trường Development (TASK-102, ADR 0003, ADR 0013).
/// Ngày hiệu lực tính tương đối theo ngày hiện tại để <see cref="ContractLifecycleJob"/> giữ nguyên trạng thái đã seed:
/// Hợp đồng <c>Approved</c> có ngày bắt đầu ở tương lai, Hợp đồng <c>Active</c> đang trong kỳ hiệu lực,
/// và Hợp đồng <c>Expired</c> đã qua ngày kết thúc.
/// </summary>
public sealed class ContractDevSeed(
    AppDbContext db,
    IAttachmentStorage storage,
    TimeProvider clock) : IDevBusinessSeeder
{
    public static readonly Guid DraftContractId = Guid.Parse("22000000-0000-0000-0000-000000000001");
    public static readonly Guid PendingApprovalContractId = Guid.Parse("22000000-0000-0000-0000-000000000002");
    public static readonly Guid RevisionRequestedContractId = Guid.Parse("22000000-0000-0000-0000-000000000003");
    public static readonly Guid RejectedContractId = Guid.Parse("22000000-0000-0000-0000-000000000004");
    public static readonly Guid ApprovedContractId = Guid.Parse("22000000-0000-0000-0000-000000000005");
    public static readonly Guid ActiveContractId = Guid.Parse("22000000-0000-0000-0000-000000000006");
    public static readonly Guid ExpiredContractId = Guid.Parse("22000000-0000-0000-0000-000000000007");
    public static readonly Guid CancelledContractId = Guid.Parse("22000000-0000-0000-0000-000000000008");

    public static readonly Guid[] AllIds =
    [
        DraftContractId,
        PendingApprovalContractId,
        RevisionRequestedContractId,
        RejectedContractId,
        ApprovedContractId,
        ActiveContractId,
        ExpiredContractId,
        CancelledContractId,
    ];

    public int Order => 30;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        DateTimeOffset Day(int offsetDays) => new(today.AddDays(offsetDays).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var tanCangId = await ResolveCustomerIdAsync(CustomerDevSeed.TanCangId, CustomerDevSeed.TanCangTaxCode, cancellationToken);
        var haiAnId = await ResolveCustomerIdAsync(CustomerDevSeed.HaiAnId, CustomerDevSeed.HaiAnTaxCode, cancellationToken);
        if (tanCangId is null || haiAnId is null)
        {
            return;
        }

        var specs = new (
            Guid Id,
            string Code,
            Guid CustomerId,
            string Name,
            DateTimeOffset EffectiveDate,
            DateTimeOffset ExpiryDate,
            decimal Value,
            string PaymentTerms,
            string ServiceTerms,
            ContractStatus Status,
            Guid OwnerId,
            DateTimeOffset CreatedAt,
            Guid AttachmentId)[]
        {
            (
                DraftContractId,
                "HD-2025-0001",
                tanCangId.Value,
                "Hợp đồng lưu bãi container mở rộng khu C",
                Day(10),
                Day(375),
                850_000_000m,
                "Thanh toán chuyển khoản trong vòng 15 ngày kể từ ngày phát hành Bảng thanh toán.",
                "Lưu bãi container hàng khô tiêu chuẩn 20ft và 40ft tại khu bãi C cảng Cát Lái.",
                ContractStatus.Draft,
                IdentitySeed.Users.MinhAnh.Id,
                now.AddDays(-2),
                Guid.Parse("22000000-0000-0000-0000-000000000101")
            ),
            (
                PendingApprovalContractId,
                "HD-2025-0002",
                tanCangId.Value,
                "Hợp đồng vận chuyển container tuyến cảng - ICD Long Bình",
                Day(15),
                Day(380),
                1_200_000_000m,
                "Đối soát sản lượng hàng tháng, thanh toán trong 20 ngày làm việc.",
                "Trung chuyển container hai chiều bằng đội xe đầu kéo từ cầu cảng về kho ICD.",
                ContractStatus.PendingApproval,
                IdentitySeed.Users.MinhAnh.Id,
                now.AddDays(-4),
                Guid.Parse("22000000-0000-0000-0000-000000000102")
            ),
            (
                RevisionRequestedContractId,
                "HD-2025-0003",
                haiAnId.Value,
                "Hợp đồng bốc xếp hàng bách hóa tại cầu bến số 2",
                Day(20),
                Day(385),
                640_000_000m,
                "Thanh toán 100% giá trị kỳ sản lượng trong vòng 15 ngày sau khi khóa kỳ.",
                "Cung cấp nhân công và cần trục bờ xếp dỡ hàng bách hóa theo lịch tàu cập cảng.",
                ContractStatus.RevisionRequested,
                IdentitySeed.Users.VanBinh.Id,
                now.AddDays(-8),
                Guid.Parse("22000000-0000-0000-0000-000000000103")
            ),
            (
                RejectedContractId,
                "HD-2025-0004",
                haiAnId.Value,
                "Hợp đồng thuê kho ngoại quan chuyên dụng hàng lạnh",
                Day(25),
                Day(390),
                450_000_000m,
                "Thanh toán định kỳ đầu mỗi quý theo diện tích thuê cố định.",
                "Thuê kho lạnh bảo quản hàng thủy sản xuất khẩu kèm giám sát nhiệt độ 24/7.",
                ContractStatus.Rejected,
                IdentitySeed.Users.VanBinh.Id,
                now.AddDays(-12),
                Guid.Parse("22000000-0000-0000-0000-000000000104")
            ),
            (
                ApprovedContractId,
                "HD-2025-0005",
                haiAnId.Value,
                "Hợp đồng khai thác và bốc xếp hàng tàu nội địa Hải An",
                Day(30),
                Day(395),
                1_800_000_000m,
                "Thanh toán chuyển khoản trong 30 ngày kể từ ngày hai bên xác nhận sản lượng kỳ.",
                "Bốc xếp container và hàng rời cho đội tàu nội địa cập cảng hàng tuần.",
                ContractStatus.Approved,
                IdentitySeed.Users.MinhAnh.Id,
                now.AddDays(-7),
                Guid.Parse("22000000-0000-0000-0000-000000000105")
            ),
            (
                ActiveContractId,
                "HD-2025-0006",
                tanCangId.Value,
                "Hợp đồng dịch vụ khai thác cảng và logistics trọn gói Tân Cảng",
                Day(-90),
                Day(275),
                2_500_000_000m,
                "Đối soát sản lượng trước ngày 05 hàng tháng; thanh toán trong 15 ngày kể từ ngày phát hành Bảng thanh toán.",
                "Bốc xếp container tại cầu cảng, lưu bãi hàng khô và vận chuyển tuyến cảng - kho ICD.",
                ContractStatus.Active,
                IdentitySeed.Users.MinhAnh.Id,
                now.AddDays(-95),
                Guid.Parse("22000000-0000-0000-0000-000000000106")
            ),
            (
                ExpiredContractId,
                "HD-2025-0007",
                tanCangId.Value,
                "Hợp đồng bốc xếp và lưu kho năm trước",
                Day(-400),
                Day(-35),
                980_000_000m,
                "Thanh toán chuyển khoản trong vòng 15 ngày sau khi đối soát kỳ cuối.",
                "Bốc xếp container và lưu bãi ngắn hạn giai đoạn năm trước.",
                ContractStatus.Expired,
                IdentitySeed.Users.MinhAnh.Id,
                now.AddDays(-405),
                Guid.Parse("22000000-0000-0000-0000-000000000107")
            ),
            (
                CancelledContractId,
                "HD-2025-0008",
                haiAnId.Value,
                "Hợp đồng trung chuyển đường thủy nội địa tuyến Hiệp Phước",
                Day(-60),
                Day(305),
                520_000_000m,
                "Thanh toán theo từng chuyến sà lan hoàn thành sau đối soát.",
                "Vận chuyển container bằng sà lan kết nối cảng Hiệp Phước (đã chấm dứt theo thỏa thuận hai bên).",
                ContractStatus.Cancelled,
                IdentitySeed.Users.VanBinh.Id,
                now.AddDays(-65),
                Guid.Parse("22000000-0000-0000-0000-000000000108")
            ),
        };

        var added = false;
        foreach (var spec in specs)
        {
            var exists = await db.Set<Contract>().AnyAsync(
                c => c.Id == spec.Id || c.Code == spec.Code,
                cancellationToken);
            if (exists)
            {
                continue;
            }

            var attachments = await DevSeedAttachment.CreatePdfJsonAsync(
                storage,
                clock,
                spec.AttachmentId,
                $"{spec.Code.ToLowerInvariant()}.pdf",
                $"Ho so hop dong mau {spec.Code}",
                spec.OwnerId,
                spec.CreatedAt,
                cancellationToken);

            db.Add(new Contract
            {
                Id = spec.Id,
                Code = spec.Code,
                CustomerId = spec.CustomerId,
                DocumentTypeId = DocumentTypeSeed.Contract.Id,
                IsAddendum = false,
                Name = spec.Name,
                EffectiveDate = spec.EffectiveDate,
                ExpiryDate = spec.ExpiryDate,
                ContractValue = spec.Value,
                Currency = "VND",
                PaymentTerms = spec.PaymentTerms,
                ServiceTerms = spec.ServiceTerms,
                Status = spec.Status,
                CustomerConfirmationStatus = spec.Id == ApprovedContractId
                    ? CustomerConfirmationStatus.PendingConfirmation
                    : CustomerConfirmationStatus.None,
                ConfirmationSentAt = spec.Id == ApprovedContractId ? now.AddHours(-3) : null,
                ConfirmationDueAt = spec.Id == ApprovedContractId ? now.AddDays(5) : null,
                Attachments = attachments,
                CreatedBy = spec.OwnerId,
                CreatedAt = spec.CreatedAt,
                UpdatedAt = spec.Status == ContractStatus.Draft ? null : spec.CreatedAt.AddDays(1),
            });
            added = true;
        }

        if (added)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        await SeedContractServicesAsync(cancellationToken);
    }

    private async Task<Guid?> ResolveCustomerIdAsync(Guid seedId, string taxCode, CancellationToken cancellationToken) =>
        await db.Set<Customer>().AsNoTracking()
            .Where(c => c.Id == seedId || c.TaxCode == taxCode)
            .OrderByDescending(c => c.Id == seedId)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task SeedContractServicesAsync(CancellationToken cancellationToken)
    {
        var pairs = new (Guid Id, Guid ContractId, Guid ServiceId, string ServiceCode)[]
        {
            (Guid.Parse("23000000-0000-0000-0000-000000000001"), ActiveContractId, PricingDevSeed.ContainerHandlingServiceId, "DV-BX-01"),
            (Guid.Parse("23000000-0000-0000-0000-000000000002"), ActiveContractId, PricingDevSeed.YardStorageServiceId, "DV-LK-01"),
            (Guid.Parse("23000000-0000-0000-0000-000000000003"), ActiveContractId, PricingDevSeed.RoadTransportServiceId, "DV-VC-01"),
            (Guid.Parse("23000000-0000-0000-0000-000000000004"), ApprovedContractId, PricingDevSeed.ContainerHandlingServiceId, "DV-BX-01"),
            (Guid.Parse("23000000-0000-0000-0000-000000000005"), ApprovedContractId, PricingDevSeed.BulkHandlingServiceId, "DV-BX-02"),
        };

        var added = false;
        foreach (var pair in pairs)
        {
            if (!await db.Set<Contract>().AnyAsync(c => c.Id == pair.ContractId, cancellationToken))
            {
                continue;
            }

            var serviceId = await db.Set<Service>().AsNoTracking()
                .Where(s => s.Id == pair.ServiceId || s.Code == pair.ServiceCode)
                .OrderByDescending(s => s.Id == pair.ServiceId)
                .Select(s => (Guid?)s.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (serviceId is null)
            {
                continue;
            }

            var exists = await db.Set<ContractService>().AnyAsync(
                cs => cs.Id == pair.Id || (cs.ContractId == pair.ContractId && cs.ServiceId == serviceId.Value),
                cancellationToken);
            if (exists)
            {
                continue;
            }

            db.Add(new ContractService
            {
                Id = pair.Id,
                ContractId = pair.ContractId,
                ServiceId = serviceId.Value,
            });
            added = true;
        }

        if (added)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
