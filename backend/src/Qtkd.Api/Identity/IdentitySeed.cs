namespace Qtkd.Api.Identity;

/// <summary>
/// Dữ liệu mẫu khởi tạo cho hệ thống (TASK-23, PB-08, PB-09):
/// - 6 Phòng ban của công ty (Kinh doanh, Khai thác, Kế toán, Pháp chế, Ban Giám đốc, Quản trị hệ thống)
/// - Tài khoản quản trị viên mặc định (admin) và người dùng mẫu cho các phòng ban
/// - Vai trò mẫu cho 6 phòng ban kèm danh sách quyền đầy đủ
/// Id cố định để migration và test luôn ra cùng một dữ liệu.
/// </summary>
public static class IdentitySeed
{
    public const string DefaultPassword = "Admin@123";

    /// <summary>
    /// Mật khẩu băm mặc định cho các tài khoản seed (PBKDF2-HMAC-SHA256, 100.000 vòng lặp) ứng với "Admin@123".
    /// </summary>
    public const string DefaultPasswordHash = "AQABhqAAAAAQwROJyTiLO6RT/S11bi+z+WlATxfwOgGk3ZhwDa8k0/FlSEUu3nZbi8zKtq7TDpcX"; // gitleaks:allow

    public static class Departments
    {
        public static readonly Department KinhDoanh = new() { Id = Guid.Parse("0b6f8a40-1c1e-4f7a-9d55-000000000001"), Code = "KINH_DOANH", Name = "Kinh doanh" };
        public static readonly Department KhaiThac = new() { Id = Guid.Parse("0b6f8a40-1c1e-4f7a-9d55-000000000002"), Code = "KHAI_THAC", Name = "Khai thác" };
        public static readonly Department KeToan = new() { Id = Guid.Parse("0b6f8a40-1c1e-4f7a-9d55-000000000003"), Code = "KE_TOAN", Name = "Kế toán" };
        public static readonly Department PhapChe = new() { Id = Guid.Parse("0b6f8a40-1c1e-4f7a-9d55-000000000004"), Code = "PHAP_CHE", Name = "Pháp chế" };
        public static readonly Department BanGiamDoc = new() { Id = Guid.Parse("0b6f8a40-1c1e-4f7a-9d55-000000000005"), Code = "BAN_GIAM_DOC", Name = "Ban Giám đốc" };
        public static readonly Department QuanTri = new() { Id = Guid.Parse("0b6f8a40-1c1e-4f7a-9d55-000000000006"), Code = "QUAN_TRI", Name = "Quản trị hệ thống" };

        public static readonly Department[] All = [KinhDoanh, KhaiThac, KeToan, PhapChe, BanGiamDoc, QuanTri];
    }

    public static class Roles
    {
        // 1. Kinh doanh
        public static readonly Role NhanVienKinhDoanh = new()
        {
            Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000001"),
            Code = RoleCodes.NhanVienKinhDoanh,
            Name = "Nhân viên Kinh doanh",
            Description = "Quản lý khách hàng, lập hồ sơ hợp đồng và bảng giá",
            Permissions =
            [
                Permissions.CustomerView, Permissions.CustomerCreate, Permissions.CustomerUpdate, Permissions.CustomerSuspend,
                Permissions.ContractView, Permissions.ContractList, Permissions.ContractCreate, Permissions.ContractUpdate, Permissions.ContractSubmit, Permissions.ContractCancel,
                Permissions.AmendmentView, Permissions.AmendmentCreate, Permissions.AmendmentUpdate, Permissions.AmendmentSubmit,
                Permissions.PriceListView, Permissions.PriceListCreate, Permissions.PriceListUpdate, Permissions.PriceListSubmit
            ]
        };

        public static readonly Role TruongPhongKinhDoanh = new()
        {
            Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000002"),
            Code = RoleCodes.TruongPhongKinhDoanh,
            Name = "Trưởng phòng Kinh doanh",
            Description = "Quản lý toàn bộ khách hàng, hợp đồng, bảng giá và giám sát tiến độ kinh doanh",
            Permissions =
            [
                Permissions.CustomerView, Permissions.CustomerCreate, Permissions.CustomerUpdate, Permissions.CustomerSuspend,
                Permissions.ContractView, Permissions.ContractList, Permissions.ContractViewAll, Permissions.ContractCreate, Permissions.ContractUpdate, Permissions.ContractSubmit, Permissions.ContractCancel,
                Permissions.AmendmentView, Permissions.AmendmentCreate, Permissions.AmendmentUpdate, Permissions.AmendmentSubmit,
                Permissions.PriceListView, Permissions.PriceListCreate, Permissions.PriceListUpdate, Permissions.PriceListSubmit
            ]
        };

        // 2. Pháp chế
        public static readonly Role NhanVienPhapChe = new()
        {
            Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000003"),
            Code = RoleCodes.NhanVienPhapChe,
            Name = "Nhân viên Pháp chế",
            Description = "Kiểm tra tính pháp lý, rà soát điều khoản hợp đồng và tham gia bước thẩm định",
            Permissions =
            [
                Permissions.ContractView, Permissions.ContractViewAll, Permissions.AmendmentView,
                Permissions.ApprovalView, Permissions.ApprovalReview
            ]
        };

        public static readonly Role TruongPhongPhapChe = new()
        {
            Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000010"),
            Code = RoleCodes.TruongPhongPhapChe,
            Name = "Trưởng phòng Pháp chế",
            Description = "Quản lý và giám sát thẩm định pháp lý hợp đồng",
            Permissions =
            [
                Permissions.ContractView, Permissions.ContractViewAll, Permissions.AmendmentView,
                Permissions.ApprovalView, Permissions.ApprovalReview
            ]
        };

        // 3. Ban Giám đốc
        public static readonly Role GiamDoc = new()
        {
            Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000004"),
            Code = RoleCodes.GiamDoc,
            Name = "Giám đốc",
            Description = "Phê duyệt các hồ sơ hợp đồng, bảng giá và các quyết định kinh doanh trọng yếu",
            Permissions =
            [
                Permissions.ContractView, Permissions.ContractViewAll, Permissions.AmendmentView,
                Permissions.PriceListView, Permissions.PriceListApprove,
                Permissions.ApprovalView, Permissions.ApprovalReview, Permissions.ApprovalApprove,
                Permissions.SettlementView, Permissions.VolumeView
            ]
        };

        // 4. Quản trị hệ thống
        public static readonly Role QuanTriHeThong = new()
        {
            Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000005"),
            Code = RoleCodes.QuanTri,
            Name = "Quản trị hệ thống",
            Description = "Toàn quyền quản trị người dùng, vai trò, phân quyền và cấu hình hệ thống",
            Permissions = Permissions.All.Except(
            [
                Permissions.CustomerView, Permissions.CustomerCreate, Permissions.CustomerUpdate, Permissions.CustomerSuspend,
                Permissions.ContractList, Permissions.ContractCreate, Permissions.ContractUpdate, Permissions.ContractSubmit,
                Permissions.VolumeAdjustLocked
            ]).ToArray()
        };

        // 5. Khai thác
        public static readonly Role NhanVienKhaiThac = new()
        {
            Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000006"),
            Code = RoleCodes.NhanVienKhaiThac,
            Name = "Nhân viên Khai thác",
            Description = "Ghi nhận, xuất bảng kê và đối soát số liệu sản lượng khai thác thực tế",
            Permissions =
            [
                Permissions.VolumeView, Permissions.VolumeImport, Permissions.VolumeReconcile,
                Permissions.ContractView, Permissions.ContractViewAll
            ]
        };

        public static readonly Role TruongPhongKhaiThac = new()
        {
            Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000007"),
            Code = RoleCodes.TruongPhongKhaiThac,
            Name = "Trưởng phòng Khai thác",
            Description = "Quản lý, đối soát, khóa kỳ và điều chỉnh sản lượng khai thác sau khóa kỳ",
            Permissions =
            [
                Permissions.VolumeView, Permissions.VolumeImport, Permissions.VolumeReconcile, Permissions.VolumeLock, Permissions.VolumeAdjustLocked,
                Permissions.ContractView, Permissions.ContractViewAll
            ]
        };

        // 6. Kế toán
        public static readonly Role NhanVienKeToan = new()
        {
            Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000008"),
            Code = RoleCodes.NhanVienKeToan,
            Name = "Nhân viên Kế toán",
            Description = "Lập bảng thanh toán dựa trên biểu giá và sản lượng, theo dõi thanh toán",
            Permissions =
            [
                Permissions.SettlementView, Permissions.SettlementCreate,
                Permissions.VolumeView, Permissions.PriceListView, Permissions.ContractView, Permissions.ContractViewAll
            ]
        };

        public static readonly Role TruongPhongKeToan = new()
        {
            Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000009"),
            Code = RoleCodes.TruongPhongKeToan,
            Name = "Trưởng phòng Kế toán",
            Description = "Quản lý bảng thanh toán, phân công người phụ trách và khóa/mở khóa kỳ thanh toán",
            Permissions =
            [
                Permissions.SettlementView, Permissions.SettlementCreate, Permissions.SettlementLock, Permissions.SettlementUnlock,
                Permissions.VolumeView, Permissions.PriceListView, Permissions.ContractView, Permissions.ContractViewAll
            ]
        };

        public static readonly Role[] All =
        [
            NhanVienKinhDoanh,
            TruongPhongKinhDoanh,
            NhanVienPhapChe,
            TruongPhongPhapChe,
            GiamDoc,
            QuanTriHeThong,
            NhanVienKhaiThac,
            TruongPhongKhaiThac,
            NhanVienKeToan,
            TruongPhongKeToan
        ];
    }

    public static class Users
    {
        // Tài khoản quản trị viên mặc định (TASK-23, UC-08, UC-07.2)
        public static readonly User Admin = Create(
            "9a7e3c51-2d4b-4f6a-8c1e-000000000000",
            "Quản trị viên hệ thống",
            "admin@abc.local",
            Departments.QuanTri,
            Roles.QuanTriHeThong,
            username: "admin",
            phone: "0901000001",
            jobTitle: "Quản trị viên"
        );

        // Kinh doanh
        public static readonly User MinhAnh = Create(
            "9a7e3c51-2d4b-4f6a-8c1e-000000000001",
            "Nguyễn Minh Anh",
            "minhanh@abc.local",
            Departments.KinhDoanh,
            Roles.NhanVienKinhDoanh,
            username: "minhanh",
            phone: "0901000002",
            jobTitle: "Nhân viên"
        );

        public static readonly User VanBinh = Create(
            "9a7e3c51-2d4b-4f6a-8c1e-000000000002",
            "Trần Văn Bình",
            "vanbinh@abc.local",
            Departments.KinhDoanh,
            Roles.NhanVienKinhDoanh,
            username: "vanbinh",
            phone: "0901000003",
            jobTitle: "Nhân viên"
        );

        public static readonly User ThuHa = Create(
            "9a7e3c51-2d4b-4f6a-8c1e-000000000003",
            "Lê Thu Hà",
            "thuha@abc.local",
            Departments.KinhDoanh,
            Roles.TruongPhongKinhDoanh,
            username: "thuha",
            phone: "0901000004",
            jobTitle: "Trưởng phòng"
        );

        // Pháp chế
        public static readonly User QuocMinh = Create(
            "9a7e3c51-2d4b-4f6a-8c1e-000000000004",
            "Phạm Quốc Minh",
            "quocminh@abc.local",
            Departments.PhapChe,
            Roles.NhanVienPhapChe,
            username: "quocminh",
            phone: "0901000005",
            jobTitle: "Nhân viên"
        );

        public static readonly User ThiTrang = Create(
            "9a7e3c51-2d4b-4f6a-8c1e-000000000005",
            "Võ Thị Trang",
            "thitrang@abc.local",
            Departments.PhapChe,
            Roles.NhanVienPhapChe,
            username: "thitrang",
            phone: "0901000006",
            jobTitle: "Nhân viên"
        );

        // Ban Giám đốc
        public static readonly User DucHung = Create(
            "9a7e3c51-2d4b-4f6a-8c1e-000000000006",
            "Hoàng Đức Hùng",
            "duchung@abc.local",
            Departments.BanGiamDoc,
            Roles.GiamDoc,
            username: "duchung",
            phone: "0901000008",
            jobTitle: "Giám đốc"
        );

        // Quản trị hệ thống (nhân sự bổ trợ cho demo Sprint 1)
        public static readonly User QuanTriVien = Create(
            "9a7e3c51-2d4b-4f6a-8c1e-000000000007",
            "Đỗ Hải Nam",
            "hainam@abc.local",
            Departments.QuanTri,
            Roles.QuanTriHeThong,
            username: "hainam",
            phone: "0901000007",
            jobTitle: "Quản trị viên"
        );

        // Khai thác
        public static readonly User MinhHoang = Create(
            "9a7e3c51-2d4b-4f6a-8c1e-000000000008",
            "Vũ Minh Hoàng",
            "minhhoang@abc.local",
            Departments.KhaiThac,
            Roles.NhanVienKhaiThac,
            username: "minhhoang",
            phone: "0901000009",
            jobTitle: "Nhân viên"
        );

        public static readonly User QuangHuy = Create(
            "9a7e3c51-2d4b-4f6a-8c1e-000000000011",
            "Lê Quang Huy",
            "quanghuy@abc.local",
            Departments.KhaiThac,
            Roles.TruongPhongKhaiThac,
            username: "quanghuy",
            phone: "0901000012",
            jobTitle: "Trưởng phòng"
        );

        // Kế toán
        public static readonly User ThuHuong = Create(
            "9a7e3c51-2d4b-4f6a-8c1e-000000000009",
            "Đặng Thu Hương",
            "thuhuong@abc.local",
            Departments.KeToan,
            Roles.NhanVienKeToan,
            username: "thuhuong",
            phone: "0901000010",
            jobTitle: "Nhân viên"
        );

        public static readonly User BaoNgoc = Create(
            "9a7e3c51-2d4b-4f6a-8c1e-000000000010",
            "Ngô Bảo Ngọc",
            "baongoc@abc.local",
            Departments.KeToan,
            Roles.TruongPhongKeToan,
            username: "baongoc",
            phone: "0901000011",
            jobTitle: "Trưởng phòng"
        );

        public static readonly User[] All =
        [
            Admin,
            MinhAnh,
            VanBinh,
            ThuHa,
            QuocMinh,
            ThiTrang,
            DucHung,
            QuanTriVien,
            MinhHoang,
            QuangHuy,
            ThuHuong,
            BaoNgoc
        ];

        private static User Create(
            string id,
            string fullName,
            string email,
            Department department,
            Role role,
            string? username = null,
            string? phone = null,
            string? jobTitle = null,
            string status = "Active",
            bool mustChangePassword = false) => new()
            {
                Id = Guid.Parse(id),
                FullName = fullName,
                Email = email,
                Username = username,
                Phone = phone,
                JobTitle = jobTitle,
                Status = status,
                MustChangePassword = mustChangePassword,
                PasswordHash = DefaultPasswordHash,
                DepartmentId = department.Id,
                RoleId = role.Id
            };
    }
}
