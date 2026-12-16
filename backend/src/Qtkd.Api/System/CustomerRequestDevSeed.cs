using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.System;

/// <summary>
/// Nạp 12 Yêu cầu khách hàng (<see cref="CustomerRequest"/>) mã <c>YC-2025-0001..0012</c>,
/// phủ đủ 3 loại: <c>ServiceRegistration</c> (4), <c>DocumentFeedback</c> (4) và <c>ContractChange</c> (4)
/// cho môi trường Development (TASK-82).
/// </summary>
public sealed class CustomerRequestDevSeed(
    AppDbContext db,
    TimeProvider clock,
    ILogger<CustomerRequestDevSeed> logger) : IDevBusinessSeeder
{
    public static readonly Guid[] AllIds = Enumerable.Range(1, 12)
        .Select(i => Guid.Parse($"81000000-0000-0000-0000-{i:000000000000}"))
        .ToArray();

    public int Order => 65;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if (await db.Set<CustomerRequest>().AnyAsync(cancellationToken))
        {
            logger.LogInformation("Bỏ qua seed bảng customer_requests vì đã có dữ liệu.");
            return;
        }

        var now = clock.GetUtcNow();

        var existingCustomerIds = await db.Set<Customer>().AsNoTracking()
            .Where(c => CustomerDevSeed.AllIds.Contains(c.Id))
            .Select(c => c.Id)
            .ToHashSetAsync(cancellationToken);

        var existingAccountIds = await db.Set<CustomerAccount>().AsNoTracking()
            .Where(a => CustomerPortalDevSeed.AllIds.Contains(a.Id))
            .Select(a => a.Id)
            .ToHashSetAsync(cancellationToken);

        var existingContractIds = await db.Set<Contract>().AsNoTracking()
            .Where(c => ContractDevSeed.AllIds.Contains(c.Id))
            .Select(c => c.Id)
            .ToHashSetAsync(cancellationToken);

        var candidates = new (CustomerRequest Request, bool RequiresCustomer, bool RequiresAccount, bool RequiresContract)[]
        {
            // 1-4: Yêu cầu đăng ký sử dụng dịch vụ công khai (UC-51)
            (new CustomerRequest
            {
                Id = AllIds[0], RequestCode = "YC-2025-0001", RequestType = "ServiceRegistration",
                CompanyName = "Công ty TNHH Logistics Phương Đông", TaxCode = "0318812345",
                Address = "Số 88 Xa Lộ Hà Nội, TP. Thủ Đức, TP. Hồ Chí Minh", Representative = "Trần Minh Quân",
                ContactName = "Nguyễn Lan Anh", ContactEmail = "lananh@phuongdong-demo.vn", ContactPhone = "0909123401",
                Content = "Đăng ký sử dụng dịch vụ bốc xếp container 20ft/40ft và lưu bãi hàng khô dự kiến 150 TEU/tháng.",
                Status = "Submitted", AssignedTo = IdentitySeed.Users.MinhAnh.Id, CreatedAt = now.AddDays(-2),
            }, false, false, false),
            (new CustomerRequest
            {
                Id = AllIds[1], RequestCode = "YC-2025-0002", RequestType = "ServiceRegistration",
                CompanyName = "Công ty Cổ phần Xuất nhập khẩu Nông sản Tây Nguyên", TaxCode = "6001234567",
                Address = "KCN Hòa Phú, TP. Buôn Ma Thuột, Tỉnh Đắk Lắk", Representative = "Lê Thanh Sơn",
                ContactName = "Phạm Thị Hồng", ContactEmail = "hong.pham@taynguyen-demo.vn", ContactPhone = "0909123402",
                Content = "Cần thuê kho ngoại quan và dịch vụ cắm điện container lạnh cho lô hàng cà phê xuất khẩu châu Âu.",
                Status = "Submitted", AssignedTo = IdentitySeed.Users.VanBinh.Id, CreatedAt = now.AddDays(-1),
            }, false, false, false),
            (new CustomerRequest
            {
                Id = AllIds[2], RequestCode = "YC-2025-0003", RequestType = "ServiceRegistration",
                CompanyName = "Công ty TNHH Thủy sản Minh Phát", TaxCode = "2001456789",
                Address = "KCN Khánh An, Huyện U Minh, Tỉnh Cà Mau", Representative = "Huỳnh Quốc Khải",
                ContactName = "Võ Ngọc Bích", ContactEmail = "bich.vo@minhphat-demo.vn", ContactPhone = "0909123403",
                Content = "Đăng ký trọn gói vận chuyển container lạnh bằng sà lan từ cảng Cà Mau về cảng Cát Lái.",
                Status = "InProgress", AssignedTo = IdentitySeed.Users.MinhAnh.Id, CreatedAt = now.AddDays(-5), UpdatedAt = now.AddDays(-3),
            }, false, false, false),
            (new CustomerRequest
            {
                Id = AllIds[3], RequestCode = "YC-2025-0004", RequestType = "ServiceRegistration",
                CompanyName = "Công ty Cổ phần Thép Miền Trung", TaxCode = "0401789012",
                Address = "KCN Hòa Khánh, Quận Liên Chiểu, TP. Đà Nẵng", Representative = "Đoàn Văn Hùng",
                ContactName = "Lê Thị Duyên", ContactEmail = "duyen.le@thepmientrung-demo.vn", ContactPhone = "0909123404",
                Content = "Đã liên hệ khảo sát nhu cầu bốc xếp hàng rời sắt thép tại cầu bến số 2 và hoàn tất tư vấn.",
                Status = "Completed", AssignedTo = IdentitySeed.Users.VanBinh.Id, CreatedAt = now.AddDays(-14), UpdatedAt = now.AddDays(-10),
            }, false, false, false),

            // 5-8: Phản hồi hồ sơ trên Cổng khách hàng (UC-54)
            (new CustomerRequest
            {
                Id = AllIds[4], RequestCode = "YC-2025-0005", RequestType = "DocumentFeedback",
                CustomerAccountId = CustomerPortalDevSeed.ViconshipAccountId, CustomerId = CustomerDevSeed.ViconshipId,
                RelatedEntityType = "Contract", RelatedEntityId = ContractDevSeed.ApprovedContract2Id,
                CompanyName = "Công ty Cổ phần Container Việt Nam (Viconship)", TaxCode = CustomerDevSeed.ViconshipTaxCode,
                ContactName = "Đoàn Thanh Tùng", ContactEmail = "portal@viconship-demo.vn", ContactPhone = "0908111010",
                Content = "Đề nghị bổ sung điều khoản miễn lưu bãi 5 ngày đầu cho container hàng nhập khẩu trước khi hai bên ký số.",
                Reason = "Cần thống nhất điều khoản miễn lưu bãi trước khi ký điện tử.",
                Status = "Submitted", AssignedTo = IdentitySeed.Users.MinhAnh.Id, CreatedAt = now.AddDays(-1),
            }, true, true, true),
            (new CustomerRequest
            {
                Id = AllIds[5], RequestCode = "YC-2025-0006", RequestType = "DocumentFeedback",
                CustomerAccountId = CustomerPortalDevSeed.HaiAnAccountId, CustomerId = CustomerDevSeed.HaiAnId,
                RelatedEntityType = "Contract", RelatedEntityId = ContractDevSeed.ApprovedContractId,
                CompanyName = "Công ty TNHH Vận tải Biển Hải An", TaxCode = CustomerDevSeed.HaiAnTaxCode,
                ContactName = "Phạm Thu Thủy", ContactEmail = "portal@haian-demo.vn", ContactPhone = "0908110202",
                Content = "Xác nhận thông tin tài khoản thụ hưởng trên Hợp đồng HD-2025-0005 cần ghi rõ tên chi nhánh ngân hàng.",
                Status = "InProgress", AssignedTo = IdentitySeed.Users.MinhAnh.Id, CreatedAt = now.AddDays(-3), UpdatedAt = now.AddDays(-2),
            }, true, true, true),
            (new CustomerRequest
            {
                Id = AllIds[6], RequestCode = "YC-2025-0007", RequestType = "DocumentFeedback",
                CustomerAccountId = CustomerPortalDevSeed.TanCangAccountId, CustomerId = CustomerDevSeed.TanCangId,
                RelatedEntityType = "Contract", RelatedEntityId = ContractDevSeed.ActiveContractId,
                CompanyName = "Công ty Cổ phần Tiếp vận Tân Cảng Sài Gòn", TaxCode = CustomerDevSeed.TanCangTaxCode,
                ContactName = "Lê Hoàng Nam", ContactEmail = "portal@tancang-demo.vn", ContactPhone = "0908110101",
                Content = "Đã kiểm tra xong dự thảo Phụ lục 01 và thống nhất danh mục dịch vụ container 40ft.",
                Status = "Completed", AssignedTo = IdentitySeed.Users.MinhAnh.Id, CreatedAt = now.AddDays(-48), UpdatedAt = now.AddDays(-47),
            }, true, true, true),
            (new CustomerRequest
            {
                Id = AllIds[7], RequestCode = "YC-2025-0008", RequestType = "DocumentFeedback",
                CustomerAccountId = CustomerPortalDevSeed.GemadeptAccountId, CustomerId = CustomerDevSeed.GemadeptId,
                RelatedEntityType = "Contract", RelatedEntityId = ContractDevSeed.ActiveContract3Id,
                CompanyName = "Công ty Cổ phần Gemadept Logistics", TaxCode = CustomerDevSeed.GemadeptTaxCode,
                ContactName = "Vũ Ngọc Lan", ContactEmail = "portal@gemadept-demo.vn", ContactPhone = "0908110404",
                Content = "Đề nghị bổ sung đầu mối liên hệ trực ca 24/7 cho dịch vụ giám sát container lạnh.",
                Status = "Completed", AssignedTo = IdentitySeed.Users.MinhAnh.Id, CreatedAt = now.AddDays(-83), UpdatedAt = now.AddDays(-82),
            }, true, true, true),

            // 9-12: Đề nghị thay đổi hợp đồng / lập Phụ lục (UC-56)
            (new CustomerRequest
            {
                Id = AllIds[8], RequestCode = "YC-2025-0009", RequestType = "ContractChange",
                CustomerAccountId = CustomerPortalDevSeed.TanCangAccountId, CustomerId = CustomerDevSeed.TanCangId,
                RelatedEntityType = "Contract", RelatedEntityId = ContractDevSeed.ActiveContractId,
                CompanyName = "Công ty Cổ phần Tiếp vận Tân Cảng Sài Gòn", TaxCode = CustomerDevSeed.TanCangTaxCode,
                ContactName = "Lê Hoàng Nam", ContactEmail = "portal@tancang-demo.vn", ContactPhone = "0908110101",
                Content = "Đề nghị lập Phụ lục gia hạn Hợp đồng HD-2025-0006 thêm 120 ngày và mở rộng tuyến ICD Sóng Thần.",
                Reason = "Tăng sản lượng mùa cao điểm quý IV.",
                Status = "InProgress", AssignedTo = IdentitySeed.Users.MinhAnh.Id, CreatedAt = now.AddDays(-4), UpdatedAt = now.AddDays(-2),
            }, true, true, true),
            (new CustomerRequest
            {
                Id = AllIds[9], RequestCode = "YC-2025-0010", RequestType = "ContractChange",
                CustomerAccountId = CustomerPortalDevSeed.HaiAnAccountId, CustomerId = CustomerDevSeed.HaiAnId,
                RelatedEntityType = "Contract", RelatedEntityId = ContractDevSeed.ActiveContract2Id,
                CompanyName = "Công ty TNHH Vận tải Biển Hải An", TaxCode = CustomerDevSeed.HaiAnTaxCode,
                ContactName = "Phạm Thu Thủy", ContactEmail = "portal@haian-demo.vn", ContactPhone = "0908110202",
                Content = "Đề nghị bổ sung dịch vụ thuê giờ xe nâng bãi Reach Stacker vào Hợp đồng HD-2025-0009.",
                Reason = "Bổ sung thiết bị xếp dỡ container 40ft.",
                Status = "Completed", AssignedTo = IdentitySeed.Users.VanBinh.Id, CreatedAt = now.AddDays(-8), UpdatedAt = now.AddDays(-5),
            }, true, true, true),
            (new CustomerRequest
            {
                Id = AllIds[10], RequestCode = "YC-2025-0011", RequestType = "ContractChange",
                CustomerAccountId = CustomerPortalDevSeed.GemadeptAccountId, CustomerId = CustomerDevSeed.GemadeptId,
                RelatedEntityType = "Contract", RelatedEntityId = ContractDevSeed.ActiveContract3Id,
                CompanyName = "Công ty Cổ phần Gemadept Logistics", TaxCode = CustomerDevSeed.GemadeptTaxCode,
                ContactName = "Vũ Ngọc Lan", ContactEmail = "portal@gemadept-demo.vn", ContactPhone = "0908110404",
                Content = "Đề nghị nâng hạn mức ổ cắm điện container lạnh thêm 40 vị trí trong 6 tháng tới.",
                Reason = "Mở rộng tuyến xuất khẩu trái cây tươi.",
                Status = "Submitted", AssignedTo = IdentitySeed.Users.MinhAnh.Id, CreatedAt = now.AddDays(-2),
            }, true, true, true),
            (new CustomerRequest
            {
                Id = AllIds[11], RequestCode = "YC-2025-0012", RequestType = "ContractChange",
                CustomerAccountId = CustomerPortalDevSeed.SotransAccountId, CustomerId = CustomerDevSeed.SotransId,
                RelatedEntityType = "Contract", RelatedEntityId = ContractDevSeed.ActiveContract4Id,
                CompanyName = "Công ty Cổ phần Kho vận Miền Nam (Sotrans)", TaxCode = CustomerDevSeed.SotransTaxCode,
                ContactName = "Lý Hoàng Yến", ContactEmail = "portal@sotrans-demo.vn", ContactPhone = "0908110808",
                Content = "Đề nghị điều chỉnh điều khoản thanh toán từ 15 ngày lên 20 ngày làm việc áp dụng từ kỳ sau.",
                Reason = "Đồng bộ chu kỳ thanh toán nội bộ của tập đoàn.",
                Status = "Submitted", AssignedTo = IdentitySeed.Users.MinhAnh.Id, CreatedAt = now.AddHours(-18),
            }, true, true, true),
        };

        var rows = new List<CustomerRequest>();
        var skipped = 0;

        foreach (var (req, reqCustomer, reqAccount, reqContract) in candidates)
        {
            if (reqCustomer && (req.CustomerId is null || !existingCustomerIds.Contains(req.CustomerId.Value)))
            {
                skipped++;
                continue;
            }

            if (reqAccount && (req.CustomerAccountId is null || !existingAccountIds.Contains(req.CustomerAccountId.Value)))
            {
                skipped++;
                continue;
            }

            if (reqContract && (req.RelatedEntityId is null || !existingContractIds.Contains(req.RelatedEntityId.Value)))
            {
                skipped++;
                continue;
            }

            rows.Add(req);
        }

        if (skipped > 0)
        {
            logger.LogWarning(
                "Bỏ qua {SkippedCount} bản ghi customer_requests vì thiếu Khách hàng, Tài khoản khách hàng hoặc Hợp đồng mẫu tương ứng.",
                skipped);
        }

        if (rows.Count > 0)
        {
            db.AddRange(rows);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
