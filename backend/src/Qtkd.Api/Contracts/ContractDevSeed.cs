using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Contracts;

/// <summary>
/// Bộ Hợp đồng và Phụ lục mẫu cho môi trường Development (TASK-102, TASK-82, ADR 0003, ADR 0013, ADR 0014).
/// Gồm 18 Hợp đồng gốc (phủ đủ 8 trạng thái + đủ 4 trạng thái xác nhận Khách hàng) và 4 Phụ lục hợp đồng,
/// kèm 34 dòng <see cref="ContractService"/>.
/// Ngày hiệu lực tính tương đối theo ngày hiện tại để <see cref="ContractLifecycleJob"/> giữ nguyên trạng thái đã seed.
/// </summary>
public sealed class ContractDevSeed(
    AppDbContext db,
    IAttachmentStorage storage,
    TimeProvider clock,
    ILogger<ContractDevSeed> logger) : IDevBusinessSeeder
{
    // 8 Hợp đồng gốc đầu tiên (giữ nguyên Guid từ TASK-102)
    public static readonly Guid DraftContractId = Guid.Parse("22000000-0000-0000-0000-000000000001");
    public static readonly Guid PendingApprovalContractId = Guid.Parse("22000000-0000-0000-0000-000000000002");
    public static readonly Guid RevisionRequestedContractId = Guid.Parse("22000000-0000-0000-0000-000000000003");
    public static readonly Guid RejectedContractId = Guid.Parse("22000000-0000-0000-0000-000000000004");
    public static readonly Guid ApprovedContractId = Guid.Parse("22000000-0000-0000-0000-000000000005");
    public static readonly Guid ActiveContractId = Guid.Parse("22000000-0000-0000-0000-000000000006");
    public static readonly Guid ExpiredContractId = Guid.Parse("22000000-0000-0000-0000-000000000007");
    public static readonly Guid CancelledContractId = Guid.Parse("22000000-0000-0000-0000-000000000008");

    // 10 Hợp đồng gốc mở rộng (TASK-82)
    public static readonly Guid ActiveContract2Id = Guid.Parse("22000000-0000-0000-0000-000000000009");
    public static readonly Guid ActiveContract3Id = Guid.Parse("22000000-0000-0000-0000-000000000010");
    public static readonly Guid ActiveContract4Id = Guid.Parse("22000000-0000-0000-0000-000000000011");
    public static readonly Guid ApprovedContract2Id = Guid.Parse("22000000-0000-0000-0000-000000000012");
    public static readonly Guid ApprovedContract3Id = Guid.Parse("22000000-0000-0000-0000-000000000013");
    public static readonly Guid PendingDirectorContractId = Guid.Parse("22000000-0000-0000-0000-000000000014");
    public static readonly Guid PendingLegalContract2Id = Guid.Parse("22000000-0000-0000-0000-000000000015");
    public static readonly Guid DraftContract2Id = Guid.Parse("22000000-0000-0000-0000-000000000016");
    public static readonly Guid RevisionRequestedContract2Id = Guid.Parse("22000000-0000-0000-0000-000000000017");
    public static readonly Guid ExpiredContract2Id = Guid.Parse("22000000-0000-0000-0000-000000000018");

    // 4 Phụ lục hợp đồng (TASK-82, ADR 0014)
    public static readonly Guid ActiveAddendumId = Guid.Parse("22000000-0000-0000-0000-000000000021");
    public static readonly Guid PendingAddendumId = Guid.Parse("22000000-0000-0000-0000-000000000022");
    public static readonly Guid ApprovedAddendumId = Guid.Parse("22000000-0000-0000-0000-000000000023");
    public static readonly Guid DraftAddendumId = Guid.Parse("22000000-0000-0000-0000-000000000024");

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
        ActiveContract2Id,
        ActiveContract3Id,
        ActiveContract4Id,
        ApprovedContract2Id,
        ApprovedContract3Id,
        PendingDirectorContractId,
        PendingLegalContract2Id,
        DraftContract2Id,
        RevisionRequestedContract2Id,
        ExpiredContract2Id,
        ActiveAddendumId,
        PendingAddendumId,
        ApprovedAddendumId,
        DraftAddendumId,
    ];

    public static readonly Guid[] AddendumIds =
    [
        ActiveAddendumId,
        PendingAddendumId,
        ApprovedAddendumId,
        DraftAddendumId,
    ];

    public int Order => 30;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await SeedContractsAsync(cancellationToken);
        await SeedContractServicesAsync(cancellationToken);
    }

    private async Task SeedContractsAsync(CancellationToken cancellationToken)
    {
        if (await db.Set<Contract>().AnyAsync(cancellationToken))
        {
            logger.LogInformation("Bỏ qua seed bảng contracts vì đã có dữ liệu.");
            return;
        }

        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        DateTimeOffset Day(int offsetDays) => new(today.AddDays(offsetDays).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var existingCustomerIds = await db.Set<Customer>().AsNoTracking()
            .Where(c => CustomerDevSeed.AllIds.Contains(c.Id))
            .Select(c => c.Id)
            .ToHashSetAsync(cancellationToken);

        var existingCustomerAccountIds = await db.Set<CustomerAccount>().AsNoTracking()
            .Where(a => CustomerPortalDevSeed.AllIds.Contains(a.Id))
            .Select(a => a.Id)
            .ToHashSetAsync(cancellationToken);

        var specs = new ContractSpec[]
        {
            // --- 8 Hợp đồng gốc đầu tiên ---
            new(DraftContractId, "HD-2025-0001", CustomerDevSeed.TanCangId, false, null,
                "Hợp đồng lưu bãi container mở rộng khu C", Day(10), Day(375), 850_000_000m, "VND",
                "Thanh toán chuyển khoản trong vòng 15 ngày kể từ ngày phát hành Bảng thanh toán.",
                "Lưu bãi container hàng khô tiêu chuẩn 20ft và 40ft tại khu bãi C cảng Cát Lái.",
                ContractStatus.Draft, CustomerConfirmationStatus.None, null, null, null, null, null,
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.ThuHuong.Id, now.AddDays(-2),
                Guid.Parse("22000000-0000-0000-0000-000000000101")),

            new(PendingApprovalContractId, "HD-2025-0002", CustomerDevSeed.TanCangId, false, null,
                "Hợp đồng vận chuyển container tuyến cảng - ICD Long Bình", Day(15), Day(380), 1_200_000_000m, "VND",
                "Đối soát sản lượng hàng tháng, thanh toán trong 20 ngày làm việc.",
                "Trung chuyển container hai chiều bằng đội xe đầu kéo từ cầu cảng về kho ICD.",
                ContractStatus.PendingApproval, CustomerConfirmationStatus.None, null, null, null, null, null,
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.ThuHuong.Id, now.AddDays(-4),
                Guid.Parse("22000000-0000-0000-0000-000000000102")),

            new(RevisionRequestedContractId, "HD-2025-0003", CustomerDevSeed.HaiAnId, false, null,
                "Hợp đồng bốc xếp hàng bách hóa tại cầu bến số 2", Day(20), Day(385), 640_000_000m, "VND",
                "Thanh toán 100% giá trị kỳ sản lượng trong vòng 15 ngày sau khi khóa kỳ.",
                "Cung cấp nhân công và cần trục bờ xếp dỡ hàng bách hóa theo lịch tàu cập cảng.",
                ContractStatus.RevisionRequested, CustomerConfirmationStatus.None, null, null, null, null, null,
                IdentitySeed.Users.VanBinh.Id, IdentitySeed.Users.BaoNgoc.Id, now.AddDays(-8),
                Guid.Parse("22000000-0000-0000-0000-000000000103")),

            new(RejectedContractId, "HD-2025-0004", CustomerDevSeed.HaiAnId, false, null,
                "Hợp đồng thuê kho ngoại quan chuyên dụng hàng lạnh", Day(25), Day(390), 450_000_000m, "VND",
                "Thanh toán định kỳ đầu mỗi quý theo diện tích thuê cố định.",
                "Thuê kho lạnh bảo quản hàng thủy sản xuất khẩu kèm giám sát nhiệt độ 24/7.",
                ContractStatus.Rejected, CustomerConfirmationStatus.None, null, null, null, null, null,
                IdentitySeed.Users.VanBinh.Id, null, now.AddDays(-12),
                Guid.Parse("22000000-0000-0000-0000-000000000104")),

            new(ApprovedContractId, "HD-2025-0005", CustomerDevSeed.HaiAnId, false, null,
                "Hợp đồng khai thác và bốc xếp hàng tàu nội địa Hải An", Day(30), Day(395), 1_800_000_000m, "VND",
                "Thanh toán chuyển khoản trong 30 ngày kể từ ngày hai bên xác nhận sản lượng kỳ.",
                "Bốc xếp container và hàng rời cho đội tàu nội địa cập cảng hàng tuần.",
                ContractStatus.Approved, CustomerConfirmationStatus.PendingConfirmation, now.AddHours(-3), now.AddDays(5), null, null, null,
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.ThuHuong.Id, now.AddDays(-7),
                Guid.Parse("22000000-0000-0000-0000-000000000105")),

            new(ActiveContractId, "HD-2025-0006", CustomerDevSeed.TanCangId, false, null,
                "Hợp đồng dịch vụ khai thác cảng và logistics trọn gói Tân Cảng", Day(-120), Day(245), 2_500_000_000m, "VND",
                "Đối soát sản lượng trước ngày 05 hàng tháng; thanh toán trong 15 ngày kể từ ngày phát hành Bảng thanh toán.",
                "Bốc xếp container tại cầu cảng, lưu bãi hàng khô và vận chuyển tuyến cảng - kho ICD.",
                ContractStatus.Active, CustomerConfirmationStatus.Confirmed, now.AddDays(-122), now.AddDays(-117),
                CustomerPortalDevSeed.TanCangAccountId, now.AddDays(-121), null,
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.ThuHuong.Id, now.AddDays(-125),
                Guid.Parse("22000000-0000-0000-0000-000000000106")),

            new(ExpiredContractId, "HD-2025-0007", CustomerDevSeed.TanCangId, false, null,
                "Hợp đồng bốc xếp và lưu kho năm trước", Day(-400), Day(-35), 980_000_000m, "VND",
                "Thanh toán chuyển khoản trong vòng 15 ngày sau khi đối soát kỳ cuối.",
                "Bốc xếp container và lưu bãi ngắn hạn giai đoạn năm trước.",
                ContractStatus.Expired, CustomerConfirmationStatus.Confirmed, now.AddDays(-402), now.AddDays(-397),
                CustomerPortalDevSeed.TanCangAccountId, now.AddDays(-401), null,
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.ThuHuong.Id, now.AddDays(-405),
                Guid.Parse("22000000-0000-0000-0000-000000000107")),

            new(CancelledContractId, "HD-2025-0008", CustomerDevSeed.HaiAnId, false, null,
                "Hợp đồng trung chuyển đường thủy nội địa tuyến Hiệp Phước", Day(-60), Day(305), 520_000_000m, "VND",
                "Thanh toán theo từng chuyến sà lan hoàn thành sau đối soát.",
                "Vận chuyển container bằng sà lan kết nối cảng Hiệp Phước (đã chấm dứt theo thỏa thuận hai bên).",
                ContractStatus.Cancelled, CustomerConfirmationStatus.None, null, null, null, null, null,
                IdentitySeed.Users.VanBinh.Id, null, now.AddDays(-65),
                Guid.Parse("22000000-0000-0000-0000-000000000108")),

            // --- 10 Hợp đồng gốc mở rộng (TASK-82) ---
            new(ActiveContract2Id, "HD-2025-0009", CustomerDevSeed.HaiAnId, false, null,
                "Hợp đồng xếp dỡ container và vận chuyển nội bộ tuyến Hải Phòng", Day(-95), Day(270), 1_950_000_000m, "VND",
                "Chốt sản lượng ngày 01 hàng tháng, thanh toán trong 15 ngày kể từ ngày phát hành Bảng thanh toán.",
                "Bốc xếp container 20ft/40ft, lưu bãi và vận chuyển nội bộ tuyến cảng - kho ngoại quan.",
                ContractStatus.Active, CustomerConfirmationStatus.Confirmed, now.AddDays(-98), now.AddDays(-93),
                CustomerPortalDevSeed.HaiAnAccountId, now.AddDays(-97), null,
                IdentitySeed.Users.VanBinh.Id, IdentitySeed.Users.BaoNgoc.Id, now.AddDays(-100),
                Guid.Parse("22000000-0000-0000-0000-000000000109")),

            new(ActiveContract3Id, "HD-2025-0010", CustomerDevSeed.GemadeptId, false, null,
                "Hợp đồng khai thác container lạnh và vận hành cẩu bờ Gemadept", Day(-80), Day(285), 3_200_000_000m, "VND",
                "Thanh toán chuyển khoản trong 20 ngày sau khi chốt sản lượng và phát hành Bảng thanh toán.",
                "Bốc xếp container 40ft, cắm điện lưu bãi container lạnh và thuê giờ cẩu giàn STS.",
                ContractStatus.Active, CustomerConfirmationStatus.Confirmed, now.AddDays(-83), now.AddDays(-78),
                CustomerPortalDevSeed.GemadeptAccountId, now.AddDays(-82), null,
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.ThuHuong.Id, now.AddDays(-85),
                Guid.Parse("22000000-0000-0000-0000-000000000110")),

            new(ActiveContract4Id, "HD-2025-0011", CustomerDevSeed.SotransId, false, null,
                "Hợp đồng lưu kho ngoại quan và trung chuyển hàng xuất khẩu Sotrans", Day(-70), Day(295), 1_650_000_000m, "VND",
                "Đối soát cuối tháng, thanh toán trong 15 ngày làm việc.",
                "Lưu kho ngoại quan theo m³, nâng hạ container bãi và vận chuyển tuyến cảng - ICD Sotrans.",
                ContractStatus.Active, CustomerConfirmationStatus.Confirmed, now.AddDays(-73), now.AddDays(-68),
                CustomerPortalDevSeed.SotransAccountId, now.AddDays(-72), null,
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.BaoNgoc.Id, now.AddDays(-75),
                Guid.Parse("22000000-0000-0000-0000-000000000111")),

            new(ApprovedContract2Id, "HD-2025-0012", CustomerDevSeed.ViconshipId, false, null,
                "Hợp đồng dịch vụ nâng hạ bãi và vận chuyển container Viconship", Day(20), Day(385), 2_100_000_000m, "VND",
                "Thanh toán chuyển khoản trong 15 ngày kể từ ngày phát hành Bảng thanh toán.",
                "Nâng hạ container tại bãi cảng, lưu bãi hàng khô và trung chuyển nội bộ.",
                ContractStatus.Approved, CustomerConfirmationStatus.FeedbackSubmitted, now.AddDays(-2), now.AddDays(3), null, null, null,
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.ThuHuong.Id, now.AddDays(-9),
                Guid.Parse("22000000-0000-0000-0000-000000000112")),

            new(ApprovedContract3Id, "HD-2025-0013", CustomerDevSeed.TransimexId, false, null,
                "Hợp đồng kho lạnh và vận tải đa phương thức Transimex", Day(15), Day(380), 2_750_000_000m, "VND",
                "Thanh toán trong vòng 20 ngày sau khi hai bên xác nhận sản lượng kỳ.",
                "Lưu bãi container lạnh, bốc xếp container 40ft và vận chuyển container tuyến cảng - kho lạnh.",
                ContractStatus.Approved, CustomerConfirmationStatus.Confirmed, now.AddDays(-3), now.AddDays(2),
                CustomerPortalDevSeed.TransimexAccountId, now.AddDays(-1), null,
                IdentitySeed.Users.VanBinh.Id, IdentitySeed.Users.BaoNgoc.Id, now.AddDays(-10),
                Guid.Parse("22000000-0000-0000-0000-000000000113")),

            new(PendingDirectorContractId, "HD-2025-0014", CustomerDevSeed.GemadeptId, false, null,
                "Hợp đồng thuê thiết bị xe nâng hạng nặng tại bến số 4", Day(25), Day(390), 1_420_000_000m, "VND",
                "Thanh toán hàng tháng theo số giờ vận hành thực tế có biên bản xác nhận.",
                "Cung cấp xe nâng reach stacker và đội ngũ vận hành theo ca tại khu bãi số 4.",
                ContractStatus.PendingApproval, CustomerConfirmationStatus.None, null, null, null, null, null,
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.ThuHuong.Id, now.AddDays(-5),
                Guid.Parse("22000000-0000-0000-0000-000000000114")),

            new(PendingLegalContract2Id, "HD-2025-0015", CustomerDevSeed.SotransId, false, null,
                "Hợp đồng xếp dỡ hàng siêu trường siêu trọng tuyến cảng mở rộng", Day(35), Day(400), 1_150_000_000m, "VND",
                "Tạm ứng 30% trước khi triển khai, thanh toán phần còn lại sau nghiệm thu.",
                "Xếp dỡ thiết bị công nghiệp quá khổ bằng cần trục chuyên dụng và vận chuyển nội bộ.",
                ContractStatus.PendingApproval, CustomerConfirmationStatus.None, null, null, null, null, null,
                IdentitySeed.Users.VanBinh.Id, IdentitySeed.Users.BaoNgoc.Id, now.AddDays(-3),
                Guid.Parse("22000000-0000-0000-0000-000000000115")),

            new(DraftContract2Id, "HD-2025-0016", CustomerDevSeed.VinafcoId, false, null,
                "Hợp đồng trung chuyển hàng rời và lưu kho ngoại quan Vinafco", Day(40), Day(405), 780_000_000m, "VND",
                "Thanh toán trong vòng 15 ngày kể từ ngày phát hành Bảng thanh toán.",
                "Bốc xếp hàng rời tại bến và lưu giữ tại kho ngoại quan có kiểm soát độ ẩm.",
                ContractStatus.Draft, CustomerConfirmationStatus.None, null, null, null, null, null,
                IdentitySeed.Users.VanBinh.Id, null, now.AddDays(-1),
                Guid.Parse("22000000-0000-0000-0000-000000000116")),

            new(RevisionRequestedContract2Id, "HD-2025-0017", CustomerDevSeed.TanCangCatLaiBranchId, false, null,
                "Hợp đồng điều phối bãi và kiểm đếm container Chi nhánh Cát Lái", Day(18), Day(383), 920_000_000m, "VND",
                "Đối soát hàng tháng, thanh toán trong 15 ngày làm việc.",
                "Nâng hạ bãi, kiểm đếm container xuất nhập tàu và vệ sinh container rỗng.",
                ContractStatus.RevisionRequested, CustomerConfirmationStatus.None, null, null, null, null, null,
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.ThuHuong.Id, now.AddDays(-6),
                Guid.Parse("22000000-0000-0000-0000-000000000117")),

            new(ExpiredContract2Id, "HD-2025-0018", CustomerDevSeed.VoscoId, false, null,
                "Hợp đồng dịch vụ lai dắt và xếp dỡ hàng rời Vosco năm trước", Day(-390), Day(-25), 1_340_000_000m, "VND",
                "Thanh toán trong vòng 20 ngày sau khi hoàn thành chuyến tàu và chốt sản lượng.",
                "Bốc xếp hàng rời và dịch vụ neo đậu hỗ trợ đội tàu Vosco.",
                ContractStatus.Expired, CustomerConfirmationStatus.None, null, null, null, null, null,
                IdentitySeed.Users.VanBinh.Id, IdentitySeed.Users.BaoNgoc.Id, now.AddDays(-395),
                Guid.Parse("22000000-0000-0000-0000-000000000118")),

            // --- 4 Phụ lục hợp đồng (ADR 0014) ---
            new(ActiveAddendumId, "HD-2025-0006-PL01", CustomerDevSeed.TanCangId, true, ActiveContractId,
                "Phụ lục 01 — Bổ sung dịch vụ container 40ft và điều chỉnh đơn giá lưu bãi", Day(-45), Day(245), 420_000_000m, "VND",
                "Áp dụng cùng điều khoản thanh toán với Hợp đồng gốc HD-2025-0006.",
                "Bổ sung dịch vụ bốc xếp container 40ft và cập nhật đơn giá lưu bãi theo sản lượng cam kết.",
                ContractStatus.Active, CustomerConfirmationStatus.Confirmed, now.AddDays(-48), now.AddDays(-43),
                CustomerPortalDevSeed.TanCangAccountId, now.AddDays(-47), ChangeTypesJson(AddendumRules.UnitPriceChange, AddendumRules.AddServiceChange),
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.ThuHuong.Id, now.AddDays(-50),
                Guid.Parse("22000000-0000-0000-0000-000000000121")),

            new(PendingAddendumId, "HD-2025-0006-PL02", CustomerDevSeed.TanCangId, true, ActiveContractId,
                "Phụ lục 02 — Gia hạn thời hạn hợp đồng và mở rộng tuyến vận chuyển ICD", Day(15), Day(365), 350_000_000m, "VND",
                "Giữ nguyên thời hạn thanh toán 15 ngày, bổ sung hạn mức công nợ tối đa 500 triệu VND.",
                "Bổ sung tuyến vận chuyển container từ cảng về ICD Sóng Thần và gia hạn thêm 120 ngày.",
                ContractStatus.PendingApproval, CustomerConfirmationStatus.None, null, null, null, null, ChangeTypesJson(AddendumRules.TermChange, AddendumRules.PaymentTermsChange),
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.ThuHuong.Id, now.AddDays(-2),
                Guid.Parse("22000000-0000-0000-0000-000000000122")),

            new(ApprovedAddendumId, "HD-2025-0009-PL01", CustomerDevSeed.HaiAnId, true, ActiveContract2Id,
                "Phụ lục 01 — Bổ sung dịch vụ vận hành xe nâng bãi cho Hải An", Day(10), Day(270), 280_000_000m, "VND",
                "Thanh toán gộp cùng Bảng thanh toán sản lượng hàng tháng của Hợp đồng HD-2025-0009.",
                "Bổ sung gói thuê giờ xe nâng bãi và nâng hạ container 40ft tại khu bãi Hải Phòng.",
                ContractStatus.Approved, CustomerConfirmationStatus.PendingConfirmation, now.AddHours(-6), now.AddDays(4), null, null, ChangeTypesJson(AddendumRules.AddServiceChange),
                IdentitySeed.Users.VanBinh.Id, IdentitySeed.Users.BaoNgoc.Id, now.AddDays(-5),
                Guid.Parse("22000000-0000-0000-0000-000000000123")),

            new(DraftAddendumId, "HD-2025-0010-PL01", CustomerDevSeed.GemadeptId, true, ActiveContract3Id,
                "Phụ lục 01 — Điều chỉnh hạn mức công suất điện container lạnh Gemadept", Day(20), Day(285), 310_000_000m, "VND",
                "Giữ nguyên điều khoản thanh toán 20 ngày theo Hợp đồng gốc HD-2025-0010.",
                "Mở rộng thêm 40 ổ cắm container lạnh trong mùa cao điểm xuất khẩu nông sản.",
                ContractStatus.Draft, CustomerConfirmationStatus.None, null, null, null, null, ChangeTypesJson(AddendumRules.UnitPriceChange),
                IdentitySeed.Users.MinhAnh.Id, IdentitySeed.Users.ThuHuong.Id, now.AddDays(-1),
                Guid.Parse("22000000-0000-0000-0000-000000000124")),
        };

        var insertedContractIds = new HashSet<Guid>();
        var skippedContracts = 0;

        // Chèn Hợp đồng gốc trước rồi mới chèn Phụ lục để đảm bảo thứ tự khóa ngoại ParentContractId
        foreach (var isAddendumPass in new[] { false, true })
        {
            var batch = new List<Contract>();
            foreach (var spec in specs.Where(s => s.IsAddendum == isAddendumPass))
            {
                if (!existingCustomerIds.Contains(spec.CustomerId))
                {
                    skippedContracts++;
                    continue;
                }

                if (spec.ParentContractId is { } parentId && !insertedContractIds.Contains(parentId))
                {
                    skippedContracts++;
                    continue;
                }

                var confirmedBy = spec.ConfirmedBy is { } accId && existingCustomerAccountIds.Contains(accId)
                    ? spec.ConfirmedBy
                    : null;

                var attachments = await DevSeedAttachment.CreatePdfJsonAsync(
                    storage,
                    clock,
                    spec.AttachmentId,
                    $"{spec.Code.ToLowerInvariant()}.pdf",
                    $"Ho so {(spec.IsAddendum ? "phu luc" : "hop dong")} mau {spec.Code}",
                    spec.OwnerId,
                    spec.CreatedAt,
                    cancellationToken);

                batch.Add(new Contract
                {
                    Id = spec.Id,
                    Code = spec.Code,
                    CustomerId = spec.CustomerId,
                    DocumentTypeId = spec.IsAddendum ? DocumentTypeSeed.Addendum.Id : DocumentTypeSeed.Contract.Id,
                    IsAddendum = spec.IsAddendum,
                    ParentContractId = spec.ParentContractId,
                    Name = spec.Name,
                    EffectiveDate = spec.EffectiveDate,
                    ExpiryDate = spec.ExpiryDate,
                    ContractValue = spec.Value,
                    Currency = spec.Currency,
                    PaymentTerms = spec.PaymentTerms,
                    ServiceTerms = spec.ServiceTerms,
                    ChangeTypes = spec.ChangeTypes,
                    Status = spec.Status,
                    CustomerConfirmationStatus = spec.ConfirmationStatus,
                    ConfirmationSentAt = spec.ConfirmationSentAt,
                    ConfirmationDueAt = spec.ConfirmationDueAt,
                    ConfirmedBy = confirmedBy,
                    ConfirmedAt = confirmedBy is not null ? spec.ConfirmedAt : null,
                    ConfirmedVersion = confirmedBy is not null ? 1 : null,
                    Attachments = attachments,
                    AssignedAccountantId = spec.AssignedAccountantId,
                    CreatedBy = spec.OwnerId,
                    CreatedAt = spec.CreatedAt,
                    UpdatedAt = spec.Status == ContractStatus.Draft ? null : spec.CreatedAt.AddDays(1),
                });
                insertedContractIds.Add(spec.Id);
            }

            if (batch.Count > 0)
            {
                db.AddRange(batch);
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        if (skippedContracts > 0)
        {
            logger.LogWarning(
                "Bỏ qua {SkippedCount} bản ghi contracts vì thiếu bản ghi cha (Customer hoặc Hợp đồng gốc) trong database.",
                skippedContracts);
        }
    }

    private async Task SeedContractServicesAsync(CancellationToken cancellationToken)
    {
        if (await db.Set<ContractService>().AnyAsync(cancellationToken))
        {
            logger.LogInformation("Bỏ qua seed bảng contract_services vì đã có dữ liệu.");
            return;
        }

        var pairs = new (Guid Id, Guid ContractId, Guid ServiceId)[]
        {
            // HD-2025-0006 (Tân Cảng - Active)
            (Guid.Parse("23000000-0000-0000-0000-000000000001"), ActiveContractId, PricingDevSeed.ContainerHandlingServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000002"), ActiveContractId, PricingDevSeed.YardStorageServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000003"), ActiveContractId, PricingDevSeed.RoadTransportServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000006"), ActiveContractId, PricingDevSeed.YardLiftServiceId),
            // HD-2025-0005 (Hải An - Approved)
            (Guid.Parse("23000000-0000-0000-0000-000000000004"), ApprovedContractId, PricingDevSeed.ContainerHandlingServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000005"), ApprovedContractId, PricingDevSeed.BulkHandlingServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000007"), ApprovedContractId, PricingDevSeed.YardStorageServiceId),
            // HD-2025-0007 (Tân Cảng - Expired)
            (Guid.Parse("23000000-0000-0000-0000-000000000008"), ExpiredContractId, PricingDevSeed.ContainerHandlingServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000009"), ExpiredContractId, PricingDevSeed.YardStorageServiceId),
            // HD-2025-0009 (Hải An - Active 2)
            (Guid.Parse("23000000-0000-0000-0000-000000000010"), ActiveContract2Id, PricingDevSeed.ContainerHandlingServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000011"), ActiveContract2Id, PricingDevSeed.Container40HandlingServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000012"), ActiveContract2Id, PricingDevSeed.YardStorageServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000013"), ActiveContract2Id, PricingDevSeed.RoadTransportServiceId),
            // HD-2025-0010 (Gemadept - Active 3)
            (Guid.Parse("23000000-0000-0000-0000-000000000014"), ActiveContract3Id, PricingDevSeed.Container40HandlingServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000015"), ActiveContract3Id, PricingDevSeed.ReeferStorageServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000016"), ActiveContract3Id, PricingDevSeed.StsCraneRentalServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000017"), ActiveContract3Id, PricingDevSeed.ReeferMonitoringServiceId),
            // HD-2025-0011 (Sotrans - Active 4)
            (Guid.Parse("23000000-0000-0000-0000-000000000018"), ActiveContract4Id, PricingDevSeed.BondedWarehouseServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000019"), ActiveContract4Id, PricingDevSeed.YardLiftServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000020"), ActiveContract4Id, PricingDevSeed.RoadTransportServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000021"), ActiveContract4Id, PricingDevSeed.BargeTransportServiceId),
            // HD-2025-0012 (Viconship - Approved 2)
            (Guid.Parse("23000000-0000-0000-0000-000000000022"), ApprovedContract2Id, PricingDevSeed.YardLiftServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000023"), ApprovedContract2Id, PricingDevSeed.YardStorageServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000024"), ApprovedContract2Id, PricingDevSeed.RoadTransportServiceId),
            // HD-2025-0013 (Transimex - Approved 3)
            (Guid.Parse("23000000-0000-0000-0000-000000000025"), ApprovedContract3Id, PricingDevSeed.Container40HandlingServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000026"), ApprovedContract3Id, PricingDevSeed.ReeferStorageServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000027"), ApprovedContract3Id, PricingDevSeed.RoadTransportServiceId),
            // HD-2025-0014 (Gemadept - PendingDirector)
            (Guid.Parse("23000000-0000-0000-0000-000000000028"), PendingDirectorContractId, PricingDevSeed.ReachStackerRentalServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000029"), PendingDirectorContractId, PricingDevSeed.StsCraneRentalServiceId),
            // HD-2025-0018 (Vosco - Expired 2)
            (Guid.Parse("23000000-0000-0000-0000-000000000030"), ExpiredContract2Id, PricingDevSeed.BulkHandlingServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000031"), ExpiredContract2Id, PricingDevSeed.BerthMooringServiceId),
            // Phụ lục
            (Guid.Parse("23000000-0000-0000-0000-000000000032"), ActiveAddendumId, PricingDevSeed.Container40HandlingServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000033"), ApprovedAddendumId, PricingDevSeed.ReachStackerRentalServiceId),
            (Guid.Parse("23000000-0000-0000-0000-000000000034"), DraftAddendumId, PricingDevSeed.ReeferStorageServiceId),
        };

        var existingContractIds = await db.Set<Contract>().AsNoTracking()
            .Where(c => AllIds.Contains(c.Id))
            .Select(c => c.Id)
            .ToHashSetAsync(cancellationToken);

        var existingServiceIds = await db.Set<Service>().AsNoTracking()
            .Where(s => PricingDevSeed.AllServiceIds.Contains(s.Id))
            .Select(s => s.Id)
            .ToHashSetAsync(cancellationToken);

        var rows = new List<ContractService>();
        var skipped = 0;
        foreach (var (id, contractId, serviceId) in pairs)
        {
            if (!existingContractIds.Contains(contractId) || !existingServiceIds.Contains(serviceId))
            {
                skipped++;
                continue;
            }

            rows.Add(new ContractService
            {
                Id = id,
                ContractId = contractId,
                ServiceId = serviceId,
            });
        }

        if (skipped > 0)
        {
            logger.LogWarning(
                "Bỏ qua {SkippedCount} bản ghi contract_services vì thiếu Hợp đồng hoặc Dịch vụ mẫu tương ứng.",
                skipped);
        }

        if (rows.Count > 0)
        {
            db.AddRange(rows);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>Nhận hằng số của <see cref="AddendumRules"/> để dữ liệu mẫu không lệch mã loại thay đổi.</summary>
    private static string ChangeTypesJson(params string[] changeTypes) => JsonSerializer.Serialize(changeTypes);

    private sealed record ContractSpec(
        Guid Id,
        string Code,
        Guid CustomerId,
        bool IsAddendum,
        Guid? ParentContractId,
        string Name,
        DateTimeOffset EffectiveDate,
        DateTimeOffset ExpiryDate,
        decimal Value,
        string Currency,
        string PaymentTerms,
        string ServiceTerms,
        ContractStatus Status,
        CustomerConfirmationStatus ConfirmationStatus,
        DateTimeOffset? ConfirmationSentAt,
        DateTimeOffset? ConfirmationDueAt,
        Guid? ConfirmedBy,
        DateTimeOffset? ConfirmedAt,
        string? ChangeTypes,
        Guid OwnerId,
        Guid? AssignedAccountantId,
        DateTimeOffset CreatedAt,
        Guid AttachmentId);
}
