namespace Qtkd.Api.Identity;

/// <summary>
/// Dữ liệu mẫu cho demo Sprint 1 (docs/deferred.md, mục "Ảnh hưởng tới các task Sprint 1").
/// Id cố định để migration và test luôn ra cùng một dữ liệu.
/// </summary>
public static class IdentitySeed
{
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
        public static readonly Role NhanVienKinhDoanh = new() { Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000001"), Code = "NV_KINH_DOANH", Name = "Nhân viên Kinh doanh" };
        public static readonly Role TruongPhongKinhDoanh = new() { Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000002"), Code = "TP_KINH_DOANH", Name = "Trưởng phòng Kinh doanh" };
        public static readonly Role NhanVienPhapChe = new() { Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000003"), Code = "NV_PHAP_CHE", Name = "Nhân viên Pháp chế" };
        public static readonly Role GiamDoc = new() { Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000004"), Code = "GIAM_DOC", Name = "Giám đốc" };
        public static readonly Role QuanTriHeThong = new() { Id = Guid.Parse("5d1c2e7b-6a3f-4b8e-a1c2-000000000005"), Code = "QUAN_TRI", Name = "Quản trị hệ thống" };

        public static readonly Role[] All = [NhanVienKinhDoanh, TruongPhongKinhDoanh, NhanVienPhapChe, GiamDoc, QuanTriHeThong];
    }

    public static class Users
    {
        public static readonly User MinhAnh = Create("9a7e3c51-2d4b-4f6a-8c1e-000000000001", "Nguyễn Minh Anh", "minhanh@abc.local", Departments.KinhDoanh, Roles.NhanVienKinhDoanh);
        public static readonly User VanBinh = Create("9a7e3c51-2d4b-4f6a-8c1e-000000000002", "Trần Văn Bình", "vanbinh@abc.local", Departments.KinhDoanh, Roles.NhanVienKinhDoanh);
        public static readonly User ThuHa = Create("9a7e3c51-2d4b-4f6a-8c1e-000000000003", "Lê Thu Hà", "thuha@abc.local", Departments.KinhDoanh, Roles.TruongPhongKinhDoanh);
        public static readonly User QuocMinh = Create("9a7e3c51-2d4b-4f6a-8c1e-000000000004", "Phạm Quốc Minh", "quocminh@abc.local", Departments.PhapChe, Roles.NhanVienPhapChe);
        public static readonly User ThiTrang = Create("9a7e3c51-2d4b-4f6a-8c1e-000000000005", "Võ Thị Trang", "thitrang@abc.local", Departments.PhapChe, Roles.NhanVienPhapChe);
        public static readonly User DucHung = Create("9a7e3c51-2d4b-4f6a-8c1e-000000000006", "Hoàng Đức Hùng", "duchung@abc.local", Departments.BanGiamDoc, Roles.GiamDoc);
        public static readonly User QuanTriVien = Create("9a7e3c51-2d4b-4f6a-8c1e-000000000007", "Đỗ Hải Nam", "hainam@abc.local", Departments.QuanTri, Roles.QuanTriHeThong);

        public static readonly User[] All = [MinhAnh, VanBinh, ThuHa, QuocMinh, ThiTrang, DucHung, QuanTriVien];

        private static User Create(string id, string fullName, string email, Department department, Role role) => new()
        {
            Id = Guid.Parse(id),
            FullName = fullName,
            Email = email,
            DepartmentId = department.Id,
            RoleId = role.Id,
        };
    }
}
