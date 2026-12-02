using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Identity;

/// <summary>
/// Kiểm thử API Quản lý Người dùng nội bộ (TASK-25, UC-08, PB-08): tạo/sửa tài khoản, chặn trùng Email và
/// Tên đăng nhập, tìm theo Phòng ban, giữ Nhật ký thao tác và không cho xóa cứng.
/// Mỗi test dọn Người dùng mình tạo để không ảnh hưởng dữ liệu seed dùng chung của bộ test.
/// </summary>
[Collection(ApiCollection.Name)]
public class UserManagementTests(ApiFactory api) : IAsyncLifetime
{
    private const string Endpoint = "/api/v1/users";
    private static int _sequence = 8100;
    private readonly List<Guid> _created = [];
    private readonly List<Guid> _createdRoles = [];
    private bool _adminLocked;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_created.Count == 0 && _createdRoles.Count == 0 && !_adminLocked)
            return;

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Mở khóa lại tài khoản seed mà test last-admin đã tạm khóa, kể cả khi test thất bại giữa chừng.
        if (_adminLocked)
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE users SET status = 'Active' WHERE id = {0}", IdentitySeed.Users.Admin.Id);
        if (_created.Count > 0)
            await db.Set<User>().Where(u => _created.Contains(u.Id)).ExecuteDeleteAsync();
        if (_createdRoles.Count > 0)
            await db.Set<Role>().Where(r => _createdRoles.Contains(r.Id)).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task Created_user_is_listed_with_department_role_and_pending_password_change()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var input = NewUserInput();

        var response = await client.PostAsJsonAsync(Endpoint, input);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetGuid();
        _created.Add(id);
        Assert.Equal(input["fullName"], created.GetProperty("fullName").GetString());
        Assert.Equal(input["email"], created.GetProperty("email").GetString());
        Assert.Equal(input["username"], created.GetProperty("username").GetString());
        Assert.Equal("Active", created.GetProperty("status").GetString());
        Assert.True(created.GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(IdentitySeed.Departments.PhapChe.Name, created.GetProperty("departmentName").GetString());
        Assert.Equal(IdentitySeed.Roles.NhanVienPhapChe.Code, created.GetProperty("roleCode").GetString());
        var location = response.Headers.Location!;
        Assert.Equal(new Uri(client.BaseAddress!, $"{Endpoint}/{id}"),
            new Uri(client.BaseAddress!, location));

        var byDepartment = await client.GetFromJsonAsync<List<JsonElement>>(
            $"{Endpoint}?departmentId={IdentitySeed.Departments.PhapChe.Id}");
        Assert.Contains(byDepartment!, u => u.GetProperty("id").GetGuid() == id
            && u.GetProperty("departmentId").GetGuid() == IdentitySeed.Departments.PhapChe.Id);

        var bySearch = await client.GetFromJsonAsync<List<JsonElement>>(
            $"{Endpoint}?q={Uri.EscapeDataString(input["username"]!.ToString()!)}");
        Assert.Contains(bySearch!, u => u.GetProperty("id").GetGuid() == id);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var audit = await db.Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(a => a.EntityId == id && a.Action == "CreateUser");
        Assert.Equal(IdentitySeed.Users.QuanTriVien.Id, audit.UserId);
        Assert.Equal("User", audit.EntityType);
        Assert.Equal(input["username"], audit.EntityCode);
        Assert.Equal("Active", audit.StatusAfter);
        Assert.Contains("Nguyễn Văn Kiểm Thử", audit.ChangesJson!);
        // Mật khẩu tạm (khi có) không bao giờ vào Nhật ký thao tác (UC-08, UC-24).
        Assert.DoesNotContain("password", audit.ChangesJson!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Duplicate_email_is_rejected_regardless_of_case()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var input = NewUserInput();
        var created = await client.PostAsJsonAsync(Endpoint, input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        _created.Add((await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());

        var retry = NewUserInput();
        retry["email"] = input["email"]!.ToString()!.ToUpperInvariant();
        var response = await client.PostAsJsonAsync(Endpoint, retry);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("user.email_exists", error.GetProperty("code").GetString());
        Assert.Equal("Email đã được sử dụng", error.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Duplicate_username_is_rejected()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var input = NewUserInput();
        var created = await client.PostAsJsonAsync(Endpoint, input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        _created.Add((await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());

        var retry = NewUserInput();
        retry["username"] = input["username"]!.ToString()!.ToUpperInvariant();
        var response = await client.PostAsJsonAsync(Endpoint, retry);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("user.username_exists", error.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Invalid_information_is_reported_per_field_without_saving()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var input = NewUserInput();
        input["fullName"] = "   ";
        input["email"] = "khong-phai-email";
        input["username"] = "tên có dấu cách";
        input["phone"] = "0903call";
        input["departmentId"] = null;
        input["roleId"] = null;

        var response = await client.PostAsJsonAsync(Endpoint, input);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("user.validation_failed", error.GetProperty("code").GetString());
        foreach (var field in new[] { "fullName", "email", "username", "phone", "departmentId", "roleId" })
            Assert.NotEmpty(error.GetProperty("errors").GetProperty(field).EnumerateArray());
    }

    [Fact]
    public async Task Unknown_department_or_role_is_reported_without_saving()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var input = NewUserInput();
        input["departmentId"] = Guid.NewGuid();
        input["roleId"] = Guid.NewGuid();

        var response = await client.PostAsJsonAsync(Endpoint, input);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEmpty(error.GetProperty("errors").GetProperty("departmentId").EnumerateArray());
        Assert.NotEmpty(error.GetProperty("errors").GetProperty("roleId").EnumerateArray());
    }

    [Fact]
    public async Task Search_and_department_filter_return_only_matching_users()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var input = NewUserInput();
        var created = await client.PostAsJsonAsync(Endpoint, input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        _created.Add(id);

        var phapChe = await client.GetFromJsonAsync<List<JsonElement>>(
            $"{Endpoint}?departmentId={IdentitySeed.Departments.PhapChe.Id}");
        Assert.All(phapChe!, u => Assert.Equal(IdentitySeed.Departments.PhapChe.Id,
            u.GetProperty("departmentId").GetGuid()));
        Assert.Contains(phapChe!, u => u.GetProperty("id").GetGuid() == id);

        var kinhDoanh = await client.GetFromJsonAsync<List<JsonElement>>(
            $"{Endpoint}?departmentId={IdentitySeed.Departments.KinhDoanh.Id}");
        Assert.DoesNotContain(kinhDoanh!, u => u.GetProperty("id").GetGuid() == id);

        var byEmail = await client.GetFromJsonAsync<List<JsonElement>>(
            $"{Endpoint}?q={Uri.EscapeDataString(input["email"]!.ToString()!)}");
        Assert.Equal(new[] { id }, byEmail!.Select(u => u.GetProperty("id").GetGuid()).ToArray());

        var byName = await client.GetFromJsonAsync<List<JsonElement>>(
            $"{Endpoint}?q={Uri.EscapeDataString(input["fullName"]!.ToString()!)}");
        Assert.Contains(byName!, u => u.GetProperty("id").GetGuid() == id);

        var activeUsers = await client.GetFromJsonAsync<List<JsonElement>>($"{Endpoint}?status=Active");
        Assert.Contains(activeUsers!, u => u.GetProperty("id").GetGuid() == id);
        Assert.All(activeUsers!, u => Assert.Equal("Active", u.GetProperty("status").GetString()));

        var lockedUsers = await client.GetFromJsonAsync<List<JsonElement>>($"{Endpoint}?status=Locked");
        Assert.DoesNotContain(lockedUsers!, u => u.GetProperty("id").GetGuid() == id);
    }

    [Fact]
    public async Task Updating_a_user_saves_new_information_and_keeps_the_username()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var input = NewUserInput();
        var created = await client.PostAsJsonAsync(Endpoint, input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        _created.Add(id);

        var update = new Dictionary<string, object?>
        {
            ["fullName"] = "Nguyễn Văn Đã Sửa",
            ["email"] = input["email"],
            ["phone"] = "+84 903 765 432",
            ["departmentId"] = IdentitySeed.Departments.BanGiamDoc.Id,
            ["roleId"] = IdentitySeed.Roles.GiamDoc.Id,
            ["jobTitle"] = "Giám đốc",
            // Tên đăng nhập không được sửa (UC-08 A3.1); gửi lên cũng bị bỏ qua.
            ["username"] = "ten-dang-nhap-khac"
        };

        var response = await client.PutAsJsonAsync($"{Endpoint}/{id}", update);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Nguyễn Văn Đã Sửa", updated.GetProperty("fullName").GetString());
        Assert.Equal("+84903765432", updated.GetProperty("phone").GetString());
        Assert.Equal(IdentitySeed.Departments.BanGiamDoc.Name, updated.GetProperty("departmentName").GetString());
        Assert.Equal(IdentitySeed.Roles.GiamDoc.Code, updated.GetProperty("roleCode").GetString());
        Assert.Equal(input["username"], updated.GetProperty("username").GetString());

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var audit = await db.Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(a => a.EntityId == id && a.Action == "UpdateUser");
        Assert.Equal(input["username"], audit.EntityCode);
        Assert.Equal("Active", audit.StatusBefore);
        Assert.Equal("Active", audit.StatusAfter);
        Assert.Contains("Nguyễn Văn Kiểm Thử", audit.ChangesJson!);
        Assert.Contains("Nguyễn Văn Đã Sửa", audit.ChangesJson!);
    }

    [Fact]
    public async Task Updating_user_with_unchanged_values_does_not_create_duplicate_audit_log()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var input = NewUserInput();
        var created = await client.PostAsJsonAsync(Endpoint, input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        _created.Add(id);

        var unchanged = new Dictionary<string, object?>
        {
            ["fullName"] = input["fullName"],
            ["email"] = input["email"],
            ["phone"] = input["phone"],
            ["departmentId"] = input["departmentId"],
            ["roleId"] = input["roleId"],
            ["jobTitle"] = input["jobTitle"]
        };

        var response = await client.PutAsJsonAsync($"{Endpoint}/{id}", unchanged);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Set<SystemAuditLog>().AsNoTracking()
            .AnyAsync(a => a.EntityId == id && a.Action == "UpdateUser"));
    }

    [Fact]
    public async Task Duplicate_email_on_update_is_rejected()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var input = NewUserInput();
        var created = await client.PostAsJsonAsync(Endpoint, input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        _created.Add(id);

        var response = await client.PutAsJsonAsync($"{Endpoint}/{id}", new Dictionary<string, object?>
        {
            ["fullName"] = "Nguyễn Văn Kiểm Thử",
            ["email"] = IdentitySeed.Users.QuocMinh.Email,
            ["departmentId"] = IdentitySeed.Departments.PhapChe.Id,
            ["roleId"] = IdentitySeed.Roles.NhanVienPhapChe.Id
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("user.email_exists", error.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Last_administrator_cannot_be_moved_to_another_role()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);
        var admin = IdentitySeed.Users.QuanTriVien;
        // Seed có hai tài khoản quản trị (Admin và QuanTriVien). Tạm khóa Admin để QuanTriVien là người
        // quản trị còn hoạt động duy nhất; DisposeAsync mở khóa lại.
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE users SET status = 'Locked' WHERE id = {0}", IdentitySeed.Users.Admin.Id);
            _adminLocked = true;
        }

        var response = await client.PutAsJsonAsync($"{Endpoint}/{admin.Id}", new Dictionary<string, object?>
        {
            ["fullName"] = admin.FullName,
            ["email"] = admin.Email,
            ["departmentId"] = admin.DepartmentId,
            ["roleId"] = IdentitySeed.Roles.GiamDoc.Id
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("user.last_admin", error.GetProperty("code").GetString());
        var unchanged = await client.GetFromJsonAsync<JsonElement>($"{Endpoint}/{admin.Id}");
        Assert.Equal(IdentitySeed.Roles.QuanTriHeThong.Code, unchanged.GetProperty("roleCode").GetString());
    }

    [Fact]
    public async Task Deleting_a_user_is_refused_and_keeps_the_account()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);

        var response = await client.DeleteAsync($"{Endpoint}/{IdentitySeed.Users.QuocMinh.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("user.delete_not_allowed", error.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"{Endpoint}/{IdentitySeed.Users.QuocMinh.Id}")).StatusCode);
    }

    [Fact]
    public async Task Unknown_user_returns_a_structured_not_found_error()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);

        var missing = await client.GetAsync($"{Endpoint}/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("user.not_found",
            (await missing.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var deleted = await client.DeleteAsync($"{Endpoint}/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, deleted.StatusCode);

        var updated = await client.PutAsJsonAsync($"{Endpoint}/{Guid.NewGuid()}", NewUserInput());
        Assert.Equal(HttpStatusCode.NotFound, updated.StatusCode);
        Assert.Equal("user.not_found",
            (await updated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Only_administrators_can_manage_users()
    {
        var anonymous = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Endpoint)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"{Endpoint}/options")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync($"{Endpoint}/{IdentitySeed.Users.QuocMinh.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(Endpoint, NewUserInput())).StatusCode);

        foreach (var user in new[] { IdentitySeed.Users.MinhAnh, IdentitySeed.Users.QuocMinh, IdentitySeed.Users.ThuHa })
        {
            using var outsider = api.CreateClientAs(user.Id);
            Assert.Equal(HttpStatusCode.Forbidden, (await outsider.GetAsync(Endpoint)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await outsider.GetAsync($"{Endpoint}/options")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await outsider.GetAsync($"{Endpoint}/{IdentitySeed.Users.QuocMinh.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await outsider.PostAsJsonAsync(Endpoint, NewUserInput())).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await outsider.PutAsJsonAsync($"{Endpoint}/{IdentitySeed.Users.QuocMinh.Id}", new { })).StatusCode);
        }
    }

    [Fact]
    public async Task Role_with_user_view_only_can_read_but_cannot_mutate_users()
    {
        Guid viewerId;
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var sequence = Interlocked.Increment(ref _sequence);
            var role = new Role
            {
                Id = Guid.NewGuid(),
                Code = $"USER_VIEW_ONLY_{sequence}",
                Name = "Xem người dùng",
                Permissions = [Permissions.UserView]
            };
            var viewer = new User
            {
                Id = Guid.NewGuid(),
                FullName = "Người xem danh sách",
                Email = $"viewer{sequence}@abc.local",
                Username = $"viewer{sequence}",
                PasswordHash = IdentitySeed.DefaultPasswordHash,
                Status = UserStatuses.Active,
                DepartmentId = IdentitySeed.Departments.QuanTri.Id,
                RoleId = role.Id
            };
            db.AddRange(role, viewer);
            await db.SaveChangesAsync();
            _createdRoles.Add(role.Id);
            _created.Add(viewer.Id);
            viewerId = viewer.Id;
        }

        using var client = api.CreateClientAs(viewerId);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Endpoint)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{Endpoint}/options")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{Endpoint}/{viewerId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Endpoint, NewUserInput())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PutAsJsonAsync($"{Endpoint}/{viewerId}", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.DeleteAsync($"{Endpoint}/{viewerId}")).StatusCode);
    }

    [Fact]
    public async Task Options_expose_the_departments_and_roles_of_the_form()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);

        var options = await client.GetFromJsonAsync<JsonElement>($"{Endpoint}/options");

        var departments = options.GetProperty("departments").EnumerateArray().ToList();
        Assert.Equal(IdentitySeed.Departments.All.Length, departments.Count);
        Assert.Contains(departments, d => d.GetProperty("code").GetString() == IdentitySeed.Departments.PhapChe.Code);
        var roles = options.GetProperty("roles").EnumerateArray().ToList();
        Assert.Contains(roles, r => r.GetProperty("code").GetString() == IdentitySeed.Roles.QuanTriHeThong.Code);
    }

    private static Dictionary<string, object?> NewUserInput()
    {
        var sequence = Interlocked.Increment(ref _sequence);
        return new()
        {
            ["fullName"] = "Nguyễn Văn Kiểm Thử",
            ["email"] = $"kiemthu{sequence}@abc.local",
            ["username"] = $"kiemthu{sequence}",
            ["phone"] = "0903 123 456",
            ["departmentId"] = IdentitySeed.Departments.PhapChe.Id,
            ["roleId"] = IdentitySeed.Roles.NhanVienPhapChe.Id,
            ["jobTitle"] = "Nhân viên"
        };
    }
}
