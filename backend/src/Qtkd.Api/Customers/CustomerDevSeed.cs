using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Customers;

/// <summary>
/// Bộ Khách hàng mẫu dùng chung cho môi trường Development (TASK-102).
/// Mã dùng chuỗi năm 2025 để không đụng mã <c>KH-{năm hiện tại}-NNNN</c> do thành viên tự tạo khi chạy app.
/// </summary>
public sealed class CustomerDevSeed(AppDbContext db, TimeProvider clock) : IDevBusinessSeeder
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

    private static readonly Guid TanCangAuditId = Guid.Parse("11000000-0000-0000-0000-000000000101");
    private static readonly Guid HaiAnAuditId = Guid.Parse("11000000-0000-0000-0000-000000000102");
    private static readonly Guid MeKongAuditId = Guid.Parse("11000000-0000-0000-0000-000000000103");

    public int Order => 10;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var createdAt = clock.GetUtcNow().AddDays(-120);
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
            }, TanCangAuditId),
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
            }, HaiAnAuditId),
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
            }, MeKongAuditId),
        };

        var added = false;
        foreach (var (customer, auditId) in items)
        {
            var exists = await db.Set<Customer>().AnyAsync(
                c => c.Id == customer.Id || c.Code == customer.Code || c.TaxCode == customer.TaxCode,
                cancellationToken);
            if (exists)
            {
                continue;
            }

            db.Add(customer);
            db.Add(new AuditLog
            {
                Id = auditId,
                CustomerId = customer.Id,
                UserId = customer.CreatedBy!.Value,
                OccurredAt = customer.CreatedAt!.Value,
            });
            added = true;
        }

        if (added)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
