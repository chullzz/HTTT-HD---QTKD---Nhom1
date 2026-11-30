using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Identity;

/// <summary>
/// Kiểm thử Đổi mật khẩu cá nhân (TASK-29, PB-26, UC-24): kiểm tra mật khẩu hiện tại,
/// chính sách độ mạnh, thu hồi phiên khác và bắt buộc đổi khi dùng mật khẩu tạm.
/// </summary>
public class PasswordPolicyTests
{
    [Theory]
    [InlineData("Admin@123", true)]
    [InlineData("KhachHang@123", true)]
    [InlineData("Abc@1234", true)]
    [InlineData("MậtKhẩu@1", true)]    // chữ hoa/thường có dấu tiếng Việt
    [InlineData("abc@1234", false)]   // thiếu chữ hoa
    [InlineData("ABC@1234", false)]   // thiếu chữ thường
    [InlineData("Abcd@abc", false)]   // thiếu chữ số
    [InlineData("Abcd1234", false)]   // thiếu ký tự đặc biệt
    [InlineData("Ábcdefg1", false)]   // chữ có dấu không phải ký tự đặc biệt
    [InlineData("Ab1@", false)]       // ngắn hơn 8 ký tự
    [InlineData("Abcdefg1Ⅷ", true)]   // Ⅷ là LetterNumber: không phải chữ cái nên tính là ký tự đặc biệt
    [InlineData("ǅbcdefg1@", false)]  // ǅ là TitlecaseLetter: không tính là chữ hoa
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Password_policy_requires_upper_lower_digit_special_and_minimum_length(string? password, bool expected)
    {
        Assert.Equal(expected, PasswordPolicy.IsValid(password));
    }

    [Theory]
    [InlineData(8, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Password_policy_enforces_the_maximum_length(int length, bool expected)
    {
        var password = "Aa1@" + new string('x', length - 4);
        Assert.Equal(expected, PasswordPolicy.IsValid(password));
    }

    [Fact]
    public void Password_policy_message_states_the_length_range()
    {
        Assert.Contains("8", PasswordPolicy.Message);
        Assert.Contains("100", PasswordPolicy.Message);
    }
}

[Collection(ApiCollection.Name)]
public class ChangePasswordTests(ApiFactory api)
{
    private const string OldPassword = "MatKhauCu@123";
    private const string NewPassword = "MatKhauMoi@456";

    private sealed record ProblemResponse(int Status, string Title, Dictionary<string, string[]>? Errors);

    // ---------- Kiểm tra mật khẩu hiện tại ----------

    [Fact]
    public async Task Wrong_current_password_is_rejected_and_password_is_unchanged()
    {
        var user = await CreateUserAsync();
        var login = await LoginAsync(user.Username!, OldPassword);
        var client = ClientWith(login.AccessToken);

        var response = await client.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest("SaiMatKhau@123", NewPassword, NewPassword));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.NotNull(problem?.Errors);
        Assert.Contains("currentPassword", problem.Errors.Keys);

        await AssertLoginSucceedsAsync(user.Username!, OldPassword);
        await AssertLoginFailsAsync(user.Username!, NewPassword);
    }

    [Fact]
    public async Task Missing_current_password_reports_field_error()
    {
        var user = await CreateUserAsync();
        var login = await LoginAsync(user.Username!, OldPassword);
        var client = ClientWith(login.AccessToken);

        var response = await client.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(null, NewPassword, NewPassword));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.NotNull(problem?.Errors);
        Assert.Contains("currentPassword", problem.Errors.Keys);
    }

    // ---------- Chính sách mật khẩu mới ----------

    [Fact]
    public async Task Weak_new_password_is_rejected()
    {
        var user = await CreateUserAsync();
        var login = await LoginAsync(user.Username!, OldPassword);
        var client = ClientWith(login.AccessToken);

        var response = await client.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(OldPassword, "abc123", "abc123"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.NotNull(problem?.Errors);
        Assert.Contains("Mật khẩu", problem.Errors["newPassword"][0]);

        await AssertLoginSucceedsAsync(user.Username!, OldPassword);
    }

    [Fact]
    public async Task Mismatched_confirmation_is_rejected()
    {
        var user = await CreateUserAsync();
        var login = await LoginAsync(user.Username!, OldPassword);
        var client = ClientWith(login.AccessToken);

        var response = await client.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(OldPassword, NewPassword, "MatKhauKhac@789"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.NotNull(problem?.Errors);
        Assert.Contains("confirmPassword", problem.Errors.Keys);
    }

    [Fact]
    public async Task New_password_must_differ_from_current_password()
    {
        var user = await CreateUserAsync();
        var login = await LoginAsync(user.Username!, OldPassword);
        var client = ClientWith(login.AccessToken);

        var response = await client.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(OldPassword, OldPassword, OldPassword));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.NotNull(problem?.Errors);
        Assert.Contains("newPassword", problem.Errors.Keys);
    }

    // ---------- Đổi mật khẩu thành công ----------

    [Fact]
    public async Task Change_password_succeeds_and_old_password_stops_working()
    {
        var user = await CreateUserAsync();
        var login = await LoginAsync(user.Username!, OldPassword);
        var client = ClientWith(login.AccessToken);

        var response = await client.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(OldPassword, NewPassword, NewPassword));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await AssertLoginFailsAsync(user.Username!, OldPassword);
        await AssertLoginSucceedsAsync(user.Username!, NewPassword);

        var updated = await GetUserAsync(user.Id);
        Assert.False(updated.MustChangePassword);
        Assert.NotNull(updated.UpdatedAt);
        Assert.True(updated.UpdatedAt >= user.UpdatedAt);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var log = await db.Set<SystemAuditLog>()
            .SingleAsync(entry => entry.UserId == user.Id && entry.Action == "ChangePassword");
        Assert.Equal(user.Username, log.EntityCode);
        Assert.DoesNotContain(NewPassword, log.Note ?? string.Empty);
        Assert.Null(log.ChangesJson);
    }

    [Fact]
    public async Task Change_password_revokes_other_sessions_but_keeps_current_one()
    {
        var user = await CreateUserAsync();
        var current = await LoginAsync(user.Username!, OldPassword);
        var other = await LoginAsync(user.Username!, OldPassword);

        var response = await ClientWith(current.AccessToken).PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(OldPassword, NewPassword, NewPassword));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(current.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(other.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task Concurrent_change_password_requests_apply_only_once()
    {
        var user = await CreateUserAsync();
        var first = await LoginAsync(user.Username!, OldPassword);
        var second = await LoginAsync(user.Username!, OldPassword);
        const string firstPassword = "MatKhauMoi@456";
        const string secondPassword = "MatKhauKhac@789";

        var firstTask = ClientWith(first.AccessToken).PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(OldPassword, firstPassword, firstPassword));
        var secondTask = ClientWith(second.AccessToken).PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(OldPassword, secondPassword, secondPassword));
        var responses = await Task.WhenAll(firstTask, secondTask);

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, response => response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized);

        var winningPassword = responses[0].StatusCode == HttpStatusCode.OK ? firstPassword : secondPassword;
        await AssertLoginSucceedsAsync(user.Username!, winningPassword);
    }

    [Fact]
    public async Task Refresh_racing_with_change_password_cannot_leave_a_live_session()
    {
        var user = await CreateUserAsync();
        var current = await LoginAsync(user.Username!, OldPassword);
        var other = await LoginAsync(user.Username!, OldPassword);

        var changeTask = ClientWith(current.AccessToken).PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(OldPassword, NewPassword, NewPassword));
        var refreshTask = api.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh-token",
            new RefreshTokenRequest(other.RefreshToken));
        var responses = await Task.WhenAll(changeTask, refreshTask);

        Assert.Equal(HttpStatusCode.OK, responses[0].StatusCode);

        if (responses[1].StatusCode == HttpStatusCode.OK)
        {
            var rotated = await responses[1].Content.ReadFromJsonAsync<RefreshTokenResponse>();
            Assert.NotNull(rotated);
            Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(rotated.AccessToken)).StatusCode);
        }
        else
        {
            Assert.Equal(HttpStatusCode.Unauthorized, responses[1].StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(current.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task Temporary_password_must_be_changed_before_using_other_functions()
    {
        var user = await CreateUserAsync(mustChangePassword: true);
        var login = await LoginAsync(user.Username!, OldPassword);
        Assert.True(login.MustChangePassword);
        Assert.True(login.User.MustChangePassword);

        // Được xem thông tin phiên của mình nhưng chưa được dùng chức năng khác (trả 403, giữ phiên để đổi mật khẩu).
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(login.AccessToken)).StatusCode);
        var blocked = await GetAsync(login.AccessToken, "/api/v1/customers");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        var blockedBody = await blocked.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("auth.must_change_password", blockedBody.GetProperty("code").GetString());

        var response = await ClientWith(login.AccessToken).PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(OldPassword, NewPassword, NewPassword));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await GetAsync(login.AccessToken, "/api/v1/customers")).StatusCode);
        var me = await GetMeAsync(login.AccessToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var summary = await me.Content.ReadFromJsonAsync<UserSummary>();
        Assert.False(summary?.MustChangePassword);
    }

    [Fact]
    public async Task Change_password_requires_authentication()
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(OldPassword, NewPassword, NewPassword));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------- Helper ----------

    private async Task<User> CreateUserAsync(bool mustChangePassword = false)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var suffix = Guid.NewGuid().ToString("N")[..10];

        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = "Người dùng Đổi mật khẩu",
            Email = $"doimk-{suffix}@example.com",
            Username = $"doimk-{suffix}",
            PasswordHash = hasher.HashPassword(OldPassword),
            Status = UserStatuses.Active,
            MustChangePassword = mustChangePassword,
            DepartmentId = IdentitySeed.Departments.KinhDoanh.Id,
            RoleId = IdentitySeed.Roles.NhanVienKinhDoanh.Id,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        db.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private async Task<User> GetUserAsync(Guid id)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<User>().AsNoTracking().SingleAsync(user => user.Id == id);
    }

    private async Task<LoginResponse> LoginAsync(string username, string password)
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(payload);
        return payload;
    }

    private async Task AssertLoginSucceedsAsync(string username, string password)
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task AssertLoginFailsAsync(string username, string password)
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, password));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private HttpClient ClientWith(string accessToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private Task<HttpResponseMessage> GetMeAsync(string accessToken) => GetAsync(accessToken, "/api/me");

    private Task<HttpResponseMessage> GetAsync(string accessToken, string path) =>
        ClientWith(accessToken).GetAsync(path);
}
