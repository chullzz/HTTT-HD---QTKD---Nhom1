using System.Text.Json;
using Qtkd.Api.Identity;

namespace Qtkd.Api.Tests.Identity;

/// <summary>
/// Kiểm thử dữ liệu khởi tạo Seed Data (TASK-23, PB-08, PB-09):
/// 1. Đủ 6 phòng ban theo CONTEXT.md
/// 2. Vai trò mẫu cho cả 6 phòng ban với danh sách quyền hợp lệ
/// 3. Tài khoản admin mặc định và người dùng mẫu
/// 4. Cơ chế băm và xác thực mật khẩu (PasswordHasher)
/// </summary>
public class IdentitySeedTests
{
    private readonly PasswordHasher _passwordHasher = new();

    [Fact]
    public void Six_departments_are_seeded_with_valid_codes_and_names()
    {
        var departments = IdentitySeed.Departments.All;

        Assert.Equal(6, departments.Length);
        Assert.All(departments, d =>
        {
            Assert.NotEqual(Guid.Empty, d.Id);
            Assert.False(string.IsNullOrWhiteSpace(d.Code));
            Assert.False(string.IsNullOrWhiteSpace(d.Name));
        });

        var codes = departments.Select(d => d.Code).ToHashSet();
        Assert.Contains("KINH_DOANH", codes);
        Assert.Contains("KHAI_THAC", codes);
        Assert.Contains("KE_TOAN", codes);
        Assert.Contains("PHAP_CHE", codes);
        Assert.Contains("BAN_GIAM_DOC", codes);
        Assert.Contains("QUAN_TRI", codes);

        // Chặn trùng Id hoặc trùng Code
        Assert.Equal(6, departments.Select(d => d.Id).Distinct().Count());
        Assert.Equal(6, codes.Count);
    }

    [Fact]
    public void Sample_roles_cover_all_six_departments_with_valid_permissions()
    {
        var roles = IdentitySeed.Roles.All;

        // Ít nhất 6 vai trò đại diện cho 6 phòng ban
        Assert.True(roles.Length >= 6);

        var codes = roles.Select(r => r.Code).ToHashSet();
        // Kiểm tra các vai trò cốt lõi cho 6 phòng ban
        Assert.Contains("NV_KINH_DOANH", codes);
        Assert.Contains("TP_KINH_DOANH", codes);
        Assert.Contains("NV_KHAI_THAC", codes);
        Assert.Contains("TP_KHAI_THAC", codes);
        Assert.Contains("NV_KE_TOAN", codes);
        Assert.Contains("TP_KE_TOAN", codes);
        Assert.Contains("NV_PHAP_CHE", codes);
        Assert.Contains("TP_PHAP_CHE", codes);
        Assert.Contains("GIAM_DOC", codes);
        Assert.Contains("QUAN_TRI", codes);

        // Mọi vai trò có Id duy nhất, mô tả và permissions hợp lệ
        Assert.Equal(roles.Length, roles.Select(r => r.Id).Distinct().Count());
        Assert.Equal(roles.Length, codes.Count);

        foreach (var role in roles)
        {
            Assert.False(string.IsNullOrWhiteSpace(role.Description));
            Assert.NotNull(role.Permissions);

            var permissions = JsonSerializer.Deserialize<string[]>(role.Permissions);
            Assert.NotNull(permissions);
            Assert.NotEmpty(permissions);

            // Tất cả quyền trong vai trò phải thuộc danh mục quyền cố định
            foreach (var perm in permissions)
            {
                Assert.Contains(perm, Permissions.All);
            }
        }

        var adminRole = roles.Single(r => r.Code == "QUAN_TRI");
        var adminPerms = JsonSerializer.Deserialize<string[]>(adminRole.Permissions!);
        Assert.Contains(Permissions.RoleView, adminPerms!);
        Assert.Contains(Permissions.RoleManage, adminPerms!);
        Assert.Contains(Permissions.UserManage, adminPerms!);
        Assert.DoesNotContain(Permissions.CustomerView, adminPerms!);
    }

    [Fact]
    public void Default_admin_account_is_configured_with_valid_credentials()
    {
        var admin = IdentitySeed.Users.Admin;

        Assert.Equal(Guid.Parse("9a7e3c51-2d4b-4f6a-8c1e-000000000000"), admin.Id);
        Assert.Equal("admin", admin.Username);
        Assert.Equal("admin@abc.local", admin.Email);
        Assert.Equal("Quản trị viên hệ thống", admin.FullName);
        Assert.Equal("Active", admin.Status);
        Assert.False(admin.MustChangePassword);
        Assert.Equal(IdentitySeed.Departments.QuanTri.Id, admin.DepartmentId);
        Assert.Equal(IdentitySeed.Roles.QuanTriHeThong.Id, admin.RoleId);

        // Xác thực mật khẩu mặc định bằng PasswordHasher
        Assert.NotNull(admin.PasswordHash);
        Assert.True(_passwordHasher.VerifyHashedPassword(admin.PasswordHash, IdentitySeed.DefaultPassword));
        Assert.False(_passwordHasher.VerifyHashedPassword(admin.PasswordHash, "WrongPassword@123"));
    }

    [Fact]
    public void All_seeded_users_belong_to_valid_departments_and_roles()
    {
        var users = IdentitySeed.Users.All;
        var departmentIds = IdentitySeed.Departments.All.Select(d => d.Id).ToHashSet();
        var roleIds = IdentitySeed.Roles.All.Select(r => r.Id).ToHashSet();

        Assert.All(users, u =>
        {
            Assert.NotEqual(Guid.Empty, u.Id);
            Assert.False(string.IsNullOrWhiteSpace(u.FullName));
            Assert.False(string.IsNullOrWhiteSpace(u.Email));
            Assert.False(string.IsNullOrWhiteSpace(u.Username));
            Assert.Equal("Active", u.Status);
            Assert.Contains(u.DepartmentId, departmentIds);
            Assert.Contains(u.RoleId, roleIds);

            // Mật khẩu băm hợp lệ cho tất cả người dùng seed
            Assert.NotNull(u.PasswordHash);
            Assert.True(_passwordHasher.VerifyHashedPassword(u.PasswordHash, IdentitySeed.DefaultPassword));
        });

        // Đảm bảo không trùng Id, Email hoặc Username
        Assert.Equal(users.Length, users.Select(u => u.Id).Distinct().Count());
        Assert.Equal(users.Length, users.Select(u => u.Email.ToLowerInvariant()).Distinct().Count());
        Assert.Equal(users.Length, users.Select(u => u.Username!.ToLowerInvariant()).Distinct().Count());
    }

    [Fact]
    public void Existing_demo_users_keep_their_original_identities()
    {
        // Đảm bảo tương thích ngược 100% với các test và chức năng demo Sprint 1
        Assert.Equal(Guid.Parse("9a7e3c51-2d4b-4f6a-8c1e-000000000001"), IdentitySeed.Users.MinhAnh.Id);
        Assert.Equal("minhanh@abc.local", IdentitySeed.Users.MinhAnh.Email);

        Assert.Equal(Guid.Parse("9a7e3c51-2d4b-4f6a-8c1e-000000000002"), IdentitySeed.Users.VanBinh.Id);
        Assert.Equal("vanbinh@abc.local", IdentitySeed.Users.VanBinh.Email);

        Assert.Equal(Guid.Parse("9a7e3c51-2d4b-4f6a-8c1e-000000000003"), IdentitySeed.Users.ThuHa.Id);
        Assert.Equal("thuha@abc.local", IdentitySeed.Users.ThuHa.Email);

        Assert.Equal(Guid.Parse("9a7e3c51-2d4b-4f6a-8c1e-000000000004"), IdentitySeed.Users.QuocMinh.Id);
        Assert.Equal("quocminh@abc.local", IdentitySeed.Users.QuocMinh.Email);

        Assert.Equal(Guid.Parse("9a7e3c51-2d4b-4f6a-8c1e-000000000005"), IdentitySeed.Users.ThiTrang.Id);
        Assert.Equal("thitrang@abc.local", IdentitySeed.Users.ThiTrang.Email);

        Assert.Equal(Guid.Parse("9a7e3c51-2d4b-4f6a-8c1e-000000000006"), IdentitySeed.Users.DucHung.Id);
        Assert.Equal("duchung@abc.local", IdentitySeed.Users.DucHung.Email);

        Assert.Equal(Guid.Parse("9a7e3c51-2d4b-4f6a-8c1e-000000000007"), IdentitySeed.Users.QuanTriVien.Id);
        Assert.Equal("hainam@abc.local", IdentitySeed.Users.QuanTriVien.Email);
    }

    [Fact]
    public void PasswordHasher_hashes_and_verifies_passwords_reliably()
    {
        var password = "SecurePassword@2026!";
        var hash = _passwordHasher.HashPassword(password);

        Assert.NotNull(hash);
        Assert.True(_passwordHasher.VerifyHashedPassword(hash, password));
        Assert.False(_passwordHasher.VerifyHashedPassword(hash, "OtherPassword@123"));
        Assert.False(_passwordHasher.VerifyHashedPassword(hash, ""));
        Assert.False(_passwordHasher.VerifyHashedPassword("invalid-base64-hash", password));
    }
}
