using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Customers;

/// <summary>
/// Bộ Khách hàng mẫu dùng chung cho môi trường Development (TASK-102, TASK-82).
/// Mã dùng chuỗi năm 2025 để không đụng mã <c>KH-{năm hiện tại}-NNNN</c> do thành viên tự tạo khi chạy app.
/// Kiểm tra từng bảng bằng <c>AnyAsync()</c>: bảng nào đã có dữ liệu thì bỏ qua, không chèn thêm.
/// </summary>
public sealed class CustomerDevSeed(
    AppDbContext db,
    TimeProvider clock,
    ILogger<CustomerDevSeed> logger) : IDevBusinessSeeder
{
    public const string TanCangCode = "KH-2025-0001";
    public const string TanCangTaxCode = "0315800101";
    public static readonly Guid TanCangId = Guid.Parse("11000000-0000-0000-0000-000000000001");

    public const string HaiAnCode = "KH-2025-0002";
    public const string HaiAnTaxCode = "0201900202";
    public static readonly Guid HaiAnId = Guid.Parse("11000000-0000-0000-0000-000000000002");

    public const string MeKongCode = "KH-2025-0003";
    public const string MeKongTaxCode = "1801700303";
    public static readonly Guid MeKongSuspendedId = Guid.Parse("11000000-0000-0000-0000-000000000003");

    public const string GemadeptCode = "KH-2025-0004";
    public const string GemadeptTaxCode = "0301116791";
    public static readonly Guid GemadeptId = Guid.Parse("11000000-0000-0000-0000-000000000004");

    public const string VinafcoCode = "KH-2025-0005";
    public const string VinafcoTaxCode = "0100105743";
    public static readonly Guid VinafcoId = Guid.Parse("11000000-0000-0000-0000-000000000005");

    public const string TanCangCatLaiBranchCode = "KH-2025-0006";
    public const string TanCangCatLaiBranchTaxCode = "0315800101-001";
    public static readonly Guid TanCangCatLaiBranchId = Guid.Parse("11000000-0000-0000-0000-000000000006");

    public const string NamHaiCode = "KH-2025-0007";
    public const string NamHaiTaxCode = "0201456789";
    public static readonly Guid NamHaiId = Guid.Parse("11000000-0000-0000-0000-000000000007");

    public const string SotransCode = "KH-2025-0008";
    public const string SotransTaxCode = "0300645369";
    public static readonly Guid SotransId = Guid.Parse("11000000-0000-0000-0000-000000000008");

    public const string VoscoCode = "KH-2025-0009";
    public const string VoscoTaxCode = "0200106490";
    public static readonly Guid VoscoId = Guid.Parse("11000000-0000-0000-0000-000000000009");

    public const string ViconshipCode = "KH-2025-0010";
    public const string ViconshipTaxCode = "0200453688";
    public static readonly Guid ViconshipId = Guid.Parse("11000000-0000-0000-0000-000000000010");

    public const string TransimexCode = "KH-2025-0011";
    public const string TransimexTaxCode = "0301874259";
    public static readonly Guid TransimexId = Guid.Parse("11000000-0000-0000-0000-000000000011");

    public const string PhuMyCode = "KH-2025-0012";
    public const string PhuMyTaxCode = "3502345678";
    public static readonly Guid PhuMySuspendedId = Guid.Parse("11000000-0000-0000-0000-000000000012");

    public static readonly Guid[] AllIds =
    [
        TanCangId,
        HaiAnId,
        MeKongSuspendedId,
        GemadeptId,
        VinafcoId,
        TanCangCatLaiBranchId,
        NamHaiId,
        SotransId,
        VoscoId,
        ViconshipId,
        TransimexId,
        PhuMySuspendedId,
    ];

    public int Order => 10;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var createdAt = clock.GetUtcNow().AddDays(-180);

        var items = new (Customer Customer, Guid AuditId)[]
        {
            (new Customer
            {
                Id = TanCangId,
                Code = TanCangCode,
                Name = "Công ty Cổ phần Tiếp vận Tân Cảng Sài Gòn",
                TaxCode = TanCangTaxCode,
                Address = "1295B Nguyễn Thị Định, Phường Cát Lái, TP. Thủ Đức, TP. Hồ Chí Minh",
                Representative = "Nguyễn Văn Hải",
                Position = "Tổng Giám đốc",
                ContactPerson = "Lê Hoàng Nam",
                Phone = "0908110101",
                Email = "nam.le@tancang-demo.vn",
                Status = CustomerStatus.Active,
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = createdAt,
            }, Guid.Parse("11000000-0000-0000-0000-000000000101")),
            (new Customer
            {
                Id = HaiAnId,
                Code = HaiAnCode,
                Name = "Công ty TNHH Vận tải Biển Hải An",
                TaxCode = HaiAnTaxCode,
                Address = "Tầng 7, Tòa nhà Hải An, Đường Đình Vũ, Quận Hải An, TP. Hải Phòng",
                Representative = "Trần Quốc Bảo",
                Position = "Giám đốc",
                ContactPerson = "Phạm Thu Thủy",
                Phone = "0908110202",
                Email = "thuy.pham@haian-demo.vn",
                Status = CustomerStatus.Active,
                CreatedBy = IdentitySeed.Users.VanBinh.Id,
                CreatedAt = createdAt.AddDays(5),
            }, Guid.Parse("11000000-0000-0000-0000-000000000102")),
            (new Customer
            {
                Id = MeKongSuspendedId,
                Code = MeKongCode,
                Name = "Công ty Cổ phần Kho vận Mê Kông",
                TaxCode = MeKongTaxCode,
                Address = "Khu công nghiệp Trà Nóc 1, Quận Bình Thủy, TP. Cần Thơ",
                Representative = "Huỳnh Minh Tâm",
                Position = "Giám đốc",
                ContactPerson = "Đặng Quốc Việt",
                Phone = "0908110303",
                Email = "viet.dang@mekong-demo.vn",
                Status = CustomerStatus.Suspended,
                SuspensionReason = "Tạm ngưng lập hợp đồng mới để đối chiếu công nợ kỳ trước.",
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = createdAt.AddDays(10),
            }, Guid.Parse("11000000-0000-0000-0000-000000000103")),
            (new Customer
            {
                Id = GemadeptId,
                Code = GemadeptCode,
                Name = "Công ty Cổ phần Gemadept Logistics",
                TaxCode = GemadeptTaxCode,
                Address = "Số 6 Lê Thánh Tôn, Phường Bến Nghé, Quận 1, TP. Hồ Chí Minh",
                Representative = "Đỗ Công Khanh",
                Position = "Phó Tổng Giám đốc",
                ContactPerson = "Vũ Ngọc Lan",
                Phone = "0908110404",
                Email = "lan.vu@gemadept-demo.vn",
                Status = CustomerStatus.Active,
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = createdAt.AddDays(15),
            }, Guid.Parse("11000000-0000-0000-0000-000000000104")),
            (new Customer
            {
                Id = VinafcoId,
                Code = VinafcoCode,
                Name = "Công ty Cổ phần Vinafco",
                TaxCode = VinafcoTaxCode,
                Address = "Thôn Tự Khoát, Xã Ngũ Hiệp, Huyện Thanh Trì, TP. Hà Nội",
                Representative = "Nguyễn Hoàng Giang",
                Position = "Tổng Giám đốc",
                ContactPerson = "Bùi Thị Mai",
                Phone = "0908110505",
                Email = "mai.bui@vinafco-demo.vn",
                Status = CustomerStatus.Active,
                CreatedBy = IdentitySeed.Users.VanBinh.Id,
                CreatedAt = createdAt.AddDays(20),
            }, Guid.Parse("11000000-0000-0000-0000-000000000105")),
            (new Customer
            {
                Id = TanCangCatLaiBranchId,
                Code = TanCangCatLaiBranchCode,
                Name = "Chi nhánh Tiếp vận Tân Cảng — Khu vực Cát Lái",
                TaxCode = TanCangCatLaiBranchTaxCode,
                Address = "Cổng B Cảng Cát Lái, Đường Võ Chí Công, TP. Thủ Đức, TP. Hồ Chí Minh",
                Representative = "Nguyễn Thành Trung",
                Position = "Giám đốc Chi nhánh",
                ContactPerson = "Trịnh Minh Khoa",
                Phone = "0908110606",
                Email = "khoa.trinh@tancang-catlai-demo.vn",
                Status = CustomerStatus.Active,
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = createdAt.AddDays(25),
            }, Guid.Parse("11000000-0000-0000-0000-000000000106")),
            (new Customer
            {
                Id = NamHaiId,
                Code = NamHaiCode,
                Name = "Công ty Cổ phần Cảng và Tiếp vận Nam Hải",
                TaxCode = NamHaiTaxCode,
                Address = "Km 108 Đường 5 mới, Quận Hồng Bàng, TP. Hải Phòng",
                Representative = "Phạm Văn Dũng",
                Position = "Giám đốc",
                ContactPerson = "Ngô Thị Hạnh",
                Phone = "0908110707",
                Email = "hanh.ngo@namhai-demo.vn",
                Status = CustomerStatus.Active,
                CreatedBy = IdentitySeed.Users.VanBinh.Id,
                CreatedAt = createdAt.AddDays(30),
            }, Guid.Parse("11000000-0000-0000-0000-000000000107")),
            (new Customer
            {
                Id = SotransId,
                Code = SotransCode,
                Name = "Công ty Cổ phần Kho vận Miền Nam (Sotrans)",
                TaxCode = SotransTaxCode,
                Address = "1B Hoàng Diệu, Phường 13, Quận 4, TP. Hồ Chí Minh",
                Representative = "Đặng Vũ Thành",
                Position = "Tổng Giám đốc",
                ContactPerson = "Lý Hoàng Yến",
                Phone = "0908110808",
                Email = "yen.ly@sotrans-demo.vn",
                Status = CustomerStatus.Active,
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = createdAt.AddDays(35),
            }, Guid.Parse("11000000-0000-0000-0000-000000000108")),
            (new Customer
            {
                Id = VoscoId,
                Code = VoscoCode,
                Name = "Công ty Cổ phần Vận tải Biển Việt Nam (Vosco)",
                TaxCode = VoscoTaxCode,
                Address = "215 Lạch Tray, Quận Ngô Quyền, TP. Hải Phòng",
                Representative = "Cao Minh Tuấn",
                Position = "Tổng Giám đốc",
                ContactPerson = "Hoàng Quốc Anh",
                Phone = "0908110909",
                Email = "anh.hoang@vosco-demo.vn",
                Status = CustomerStatus.Active,
                CreatedBy = IdentitySeed.Users.VanBinh.Id,
                CreatedAt = createdAt.AddDays(40),
            }, Guid.Parse("11000000-0000-0000-0000-000000000109")),
            (new Customer
            {
                Id = ViconshipId,
                Code = ViconshipCode,
                Name = "Công ty Cổ phần Container Việt Nam (Viconship)",
                TaxCode = ViconshipTaxCode,
                Address = "11 Võ Thị Sáu, Quận Ngô Quyền, TP. Hải Phòng",
                Representative = "Tạ Công Thông",
                Position = "Tổng Giám đốc",
                ContactPerson = "Đoàn Thanh Tùng",
                Phone = "0908111010",
                Email = "tung.doan@viconship-demo.vn",
                Status = CustomerStatus.Active,
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = createdAt.AddDays(45),
            }, Guid.Parse("11000000-0000-0000-0000-000000000110")),
            (new Customer
            {
                Id = TransimexId,
                Code = TransimexCode,
                Name = "Công ty Cổ phần Transimex",
                TaxCode = TransimexTaxCode,
                Address = "172 Hai Bà Trưng, Phường Đa Kao, Quận 1, TP. Hồ Chí Minh",
                Representative = "Lê Duy Hiệp",
                Position = "Tổng Giám đốc",
                ContactPerson = "Phan Thị Bích Ngọc",
                Phone = "0908111111",
                Email = "ngoc.phan@transimex-demo.vn",
                Status = CustomerStatus.Active,
                CreatedBy = IdentitySeed.Users.VanBinh.Id,
                CreatedAt = createdAt.AddDays(50),
            }, Guid.Parse("11000000-0000-0000-0000-000000000111")),
            (new Customer
            {
                Id = PhuMySuspendedId,
                Code = PhuMyCode,
                Name = "Công ty TNHH Kho bãi Cảng Phú Mỹ",
                TaxCode = PhuMyTaxCode,
                Address = "Khu công nghiệp Phú Mỹ 1, Thị xã Phú Mỹ, Tỉnh Bà Rịa - Vũng Tàu",
                Representative = "Võ Văn Kiệt",
                Position = "Giám đốc",
                ContactPerson = "Nguyễn Thị Cẩm Tú",
                Phone = "0908111212",
                Email = "tu.nguyen@phumy-demo.vn",
                Status = CustomerStatus.Suspended,
                SuspensionReason = "Khách hàng đang tái cơ cấu kho bãi, tạm ngưng ký mới theo thông báo số 14/TB-PM.",
                CreatedBy = IdentitySeed.Users.VanBinh.Id,
                CreatedAt = createdAt.AddDays(55),
            }, Guid.Parse("11000000-0000-0000-0000-000000000112")),
        };

        if (!await db.Set<Customer>().AnyAsync(cancellationToken))
        {
            db.AddRange(items.Select(i => i.Customer));
            await db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            logger.LogInformation("Bỏ qua seed bảng customers vì đã có dữ liệu.");
        }

        if (!await db.Set<AuditLog>().AnyAsync(cancellationToken))
        {
            var existingCustomerIds = await db.Set<Customer>().AsNoTracking()
                .Where(c => AllIds.Contains(c.Id))
                .Select(c => c.Id)
                .ToHashSetAsync(cancellationToken);

            var logs = new List<AuditLog>();
            var skipped = 0;
            foreach (var (customer, auditId) in items)
            {
                if (!existingCustomerIds.Contains(customer.Id))
                {
                    skipped++;
                    continue;
                }

                logs.Add(new AuditLog
                {
                    Id = auditId,
                    CustomerId = customer.Id,
                    UserId = customer.CreatedBy!.Value,
                    OccurredAt = customer.CreatedAt!.Value,
                });
            }

            if (skipped > 0)
            {
                logger.LogWarning(
                    "Bỏ qua {SkippedCount} bản ghi customer_audit_logs vì bảng customers không chứa đủ Khách hàng mẫu tương ứng.",
                    skipped);
            }

            if (logs.Count > 0)
            {
                db.AddRange(logs);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            logger.LogInformation("Bỏ qua seed bảng customer_audit_logs vì đã có dữ liệu.");
        }
    }
}
