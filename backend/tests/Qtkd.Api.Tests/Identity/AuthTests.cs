using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Identity;

/// <summary>
/// Bộ kiểm thử tự động cho chức năng Đăng nhập / Đăng xuất / JWT Session / Khóa tài khoản (TASK-24, PB-07).
/// </summary>
public class AuthTokenUnitTests
{
    private readonly JwtOptions _options = TestAuth.Options;
    private readonly TokenService _tokenService;

    public AuthTokenUnitTests()
    {
        _tokenService = new TokenService(Options.Create(_options));
    }

    [Fact]
    public void Access_token_contains_all_required_user_claims()
    {
        var seed = IdentitySeed.Users.QuocMinh;
        // Dùng bản sao: gán Department/Role lên đối tượng seed dùng chung sẽ làm hỏng việc nạp seed của test khác.
        var quocMinh = new User
        {
            Id = seed.Id,
            FullName = seed.FullName,
            Email = seed.Email,
            Username = seed.Username,
            Department = IdentitySeed.Departments.PhapChe,
            Role = IdentitySeed.Roles.NhanVienPhapChe
        };

        var (tokenString, expiresAt) = _tokenService.GenerateAccessToken(quocMinh);

        Assert.False(string.IsNullOrWhiteSpace(tokenString));
        Assert.True(expiresAt > DateTimeOffset.UtcNow);

        var handler = new JwtSecurityTokenHandler();
        var principal = handler.ValidateToken(tokenString, new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = _options.Issuer,
            ValidateAudience = true,
            ValidAudience = _options.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = _options.SecurityKey,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero
        }, out _);

        Assert.NotNull(principal);
        Assert.Equal(quocMinh.Id.ToString(), principal.FindFirstValue(AppClaimTypes.UserId));
        Assert.Equal(quocMinh.FullName, principal.FindFirstValue(AppClaimTypes.FullName));
        Assert.Equal("PHAP_CHE", principal.FindFirstValue(AppClaimTypes.DepartmentCode));
        Assert.Equal("NV_PHAP_CHE", principal.FindFirstValue(AppClaimTypes.RoleCode));
        Assert.Equal(UserTypes.InternalUser, principal.FindFirstValue(AppClaimTypes.UserType));
    }

    [Fact]
    public void Refresh_token_is_secure_and_hash_is_deterministic()
    {
        var (token, expiresAt) = _tokenService.GenerateRefreshToken();

        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.True(token.Length >= 64);
        Assert.True(expiresAt > DateTimeOffset.UtcNow.AddDays(6));

        var hash1 = _tokenService.HashToken(token);
        var hash2 = _tokenService.HashToken(token);

        Assert.Equal(hash1, hash2);
        Assert.Equal(64, hash1.Length); // Hex SHA-256
    }

    [Fact]
    public void Refresh_token_lifetime_matches_remember_me_and_custom_jwt_options()
    {
        var defaultBefore = DateTimeOffset.UtcNow;
        var (_, nonRememberedExpires) = _tokenService.GenerateRefreshToken(rememberMe: false);
        var (_, rememberedExpires) = _tokenService.GenerateRefreshToken(rememberMe: true);

        Assert.InRange((nonRememberedExpires - defaultBefore).TotalDays, 6.99, 7.01);
        Assert.InRange((rememberedExpires - defaultBefore).TotalDays, 29.99, 30.01);

        var customService = new TokenService(Options.Create(new JwtOptions
        {
            Key = TestAuth.JwtKey,
            RefreshTokenLifetimeDays = 14,
            RememberMeRefreshTokenLifetimeDays = 45
        }));

        var customBefore = DateTimeOffset.UtcNow;
        var (_, customNonRememberedExpires) = customService.GenerateRefreshToken(rememberMe: false);
        var (_, customRememberedExpires) = customService.GenerateRefreshToken(rememberMe: true);

        Assert.InRange((customNonRememberedExpires - customBefore).TotalDays, 13.99, 14.01);
        Assert.InRange((customRememberedExpires - customBefore).TotalDays, 44.99, 45.01);
    }

    [Theory]
    [InlineData("Jwt:RefreshTokenLifetimeDays", "0")]
    [InlineData("Jwt:RefreshTokenLifetimeDays", "-1")]
    [InlineData("Jwt:RememberMeRefreshTokenLifetimeDays", "0")]
    [InlineData("Jwt:RememberMeRefreshTokenLifetimeDays", "-5")]
    public void Invalid_refresh_token_lifetime_configuration_throws_on_startup(string key, string value)
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = TestAuth.JwtKey,
                [key] = value
            })
            .Build();

        Assert.Throws<InvalidOperationException>(() =>
            services.AddIdentityModule(new StubWebHostEnvironment(), config));
    }

    private sealed class StubWebHostEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Qtkd.Api.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}

[Collection(ApiCollection.Name)]
public class AuthIntegrationTests(ApiFactory api)
{
    [Fact]
    public async Task Request_without_token_returns_401_unauthorized()
    {
        var client = api.CreateClient();
        var response = await client.GetAsync("/api/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_correct_username_and_password_succeeds()
    {
        var client = api.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: "admin",
            Password: IdentitySeed.DefaultPassword
        ));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<LoginResponse>();

        Assert.NotNull(result);
        Assert.False(string.IsNullOrWhiteSpace(result.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(result.RefreshToken));
        Assert.True(result.ExpiresIn > 0);
        Assert.Equal("admin@abc.local", result.User.Email);
        Assert.Equal("QUAN_TRI", result.User.RoleCode);

        // Kiểm tra token này gọi được /api/me
        client.DefaultRequestHeaders.Authorization = new global::System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", result.AccessToken);
        var meResponse = await client.GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
    }

    [Fact]
    public async Task Login_with_correct_email_succeeds()
    {
        var client = api.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: "minhanh@abc.local",
            Password: IdentitySeed.DefaultPassword
        ));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(result);
        Assert.Equal("Nguyễn Minh Anh", result.User.FullName);
    }

    [Fact]
    public async Task Login_with_nonexistent_user_returns_401()
    {
        var client = api.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: "user_not_exist_9999",
            Password: "WrongPassword123"
        ));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_401()
    {
        var client = api.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: "vanbinh",
            Password: "WrongPassword!123"
        ));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_empty_inputs_returns_400()
    {
        var client = api.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: "",
            Password: ""
        ));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_5_times_wrong_locks_account_temporarily_for_15_minutes()
    {
        var client = api.CreateClient();
        var targetUser = "baongoc";

        // Thử sai 4 lần -> đều trả 401
        for (var i = 1; i <= 4; i++)
        {
            var res = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
                UsernameOrEmail: targetUser,
                Password: "WrongPassword!"
            ));
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }

        // Lần thứ 5 sai -> bị tạm khóa, trả 423 Locked
        var fifthRes = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: targetUser,
            Password: "WrongPassword!"
        ));
        Assert.Equal((HttpStatusCode)423, fifthRes.StatusCode);

        // Lần thứ 6 dù gõ đúng mật khẩu -> vẫn bị từ chối với 423 Locked do đang trong thời gian tạm khóa
        var sixthRes = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: targetUser,
            Password: IdentitySeed.DefaultPassword
        ));
        Assert.Equal((HttpStatusCode)423, sixthRes.StatusCode);
    }

    [Fact]
    public async Task Refresh_token_rotates_and_invalidates_old_token()
    {
        var client = api.CreateClient();
        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: "quocminh",
            Password: IdentitySeed.DefaultPassword
        ));
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var loginData = await loginRes.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(loginData);

        // Gia hạn phiên thành công với Refresh Token ban đầu
        var refreshRes = await client.PostAsJsonAsync("/api/v1/auth/refresh-token", new RefreshTokenRequest(
            RefreshToken: loginData.RefreshToken
        ));
        Assert.Equal(HttpStatusCode.OK, refreshRes.StatusCode);
        var refreshData = await refreshRes.Content.ReadFromJsonAsync<RefreshTokenResponse>();
        Assert.NotNull(refreshData);
        Assert.NotEqual(loginData.RefreshToken, refreshData.RefreshToken);

        // Thử dùng lại Refresh Token cũ -> Bị từ chối 401 (chống tấn công phát lại - token reuse detection)
        var reuseRes = await client.PostAsJsonAsync("/api/v1/auth/refresh-token", new RefreshTokenRequest(
            RefreshToken: loginData.RefreshToken
        ));
        Assert.Equal(HttpStatusCode.Unauthorized, reuseRes.StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_refresh_token()
    {
        var client = api.CreateClient();
        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: "duchung",
            Password: IdentitySeed.DefaultPassword
        ));
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var loginData = await loginRes.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(loginData);

        // Đăng xuất
        var logoutRes = await client.PostAsJsonAsync("/api/v1/auth/logout", new LogoutRequest(
            RefreshToken: loginData.RefreshToken
        ));
        Assert.Equal(HttpStatusCode.OK, logoutRes.StatusCode);

        // Refresh token đã bị thu hồi -> gọi refresh-token phải trả 401
        var refreshRes = await client.PostAsJsonAsync("/api/v1/auth/refresh-token", new RefreshTokenRequest(
            RefreshToken: loginData.RefreshToken
        ));
        Assert.Equal(HttpStatusCode.Unauthorized, refreshRes.StatusCode);
    }

    // ---- Bổ sung cho các ô nghiệm thu 3, 4, 6, 7 của TASK-24 ----

    [Fact]
    public async Task Login_with_account_locked_by_admin_returns_403()
    {
        await SetUserStateAsync("thuhuong", UserStatuses.Locked);
        try
        {
            var response = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
                UsernameOrEmail: "thuhuong",
                Password: IdentitySeed.DefaultPassword));

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
        finally
        {
            await SetUserStateAsync("thuhuong", "Active");
        }
    }

    [Fact]
    public async Task Access_token_stops_working_after_logout()
    {
        var login = await LoginAsync("minhhoang");
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new global::System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", login.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/me")).StatusCode);

        var logout = await client.PostAsJsonAsync("/api/v1/auth/logout", new LogoutRequest(RefreshToken: login.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);

        // Đăng xuất xong, access token cũ (chưa hết hạn) không còn gọi được API: phải đăng nhập lại.
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task Old_access_token_stops_working_after_refresh_rotation()
    {
        var login = await LoginAsync("vanbinh");
        var refreshRes = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh-token",
            new RefreshTokenRequest(RefreshToken: login.RefreshToken));
        var refreshed = await refreshRes.Content.ReadFromJsonAsync<RefreshTokenResponse>();
        Assert.NotNull(refreshed);

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(login.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(refreshed.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task Access_token_is_rejected_when_account_gets_locked_mid_session()
    {
        var login = await LoginAsync("thuha");
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(login.AccessToken)).StatusCode);

        await SetUserStateAsync("thuha", UserStatuses.Locked);
        try
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(login.AccessToken)).StatusCode);
        }
        finally
        {
            await SetUserStateAsync("thuha", "Active");
        }
    }

    [Fact]
    public async Task Expired_access_token_returns_401()
    {
        var user = IdentitySeed.Users.QuocMinh;
        var token = TestAuth.CreateToken(
            user.Id, user.FullName, "PHAP_CHE", "NV_PHAP_CHE",
            notBefore: DateTimeOffset.UtcNow.AddHours(-2),
            expires: DateTimeOffset.UtcNow.AddHours(-1));

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(token)).StatusCode);
    }

    [Fact]
    public async Task Valid_signature_without_a_session_returns_401()
    {
        var user = IdentitySeed.Users.QuocMinh;
        var token = TestAuth.CreateToken(user.Id, user.FullName, "PHAP_CHE", "NV_PHAP_CHE");

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(token)).StatusCode);
    }

    [Fact]
    public async Task Legacy_dev_user_header_no_longer_authenticates()
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Add("X-Dev-User", IdentitySeed.Users.Admin.Id.ToString());

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task Admin_login_records_audit_log_while_normal_user_login_does_not()
    {
        var client = api.CreateClient();

        // 1. User thường đăng nhập (minhanh)
        var normalLoginResponse = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: "minhanh@abc.local",
            Password: IdentitySeed.DefaultPassword));
        Assert.Equal(HttpStatusCode.OK, normalLoginResponse.StatusCode);

        // 2. Quản trị viên đăng nhập (admin)
        var adminLoginResponse = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: "admin",
            Password: IdentitySeed.DefaultPassword));
        Assert.Equal(HttpStatusCode.OK, adminLoginResponse.StatusCode);

        // 3. Kiểm tra nhật ký kiểm toán trong cơ sở dữ liệu
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var adminUser = await db.Set<User>().SingleAsync(u => u.Username == "admin");
        var normalUser = await db.Set<User>().SingleAsync(u => u.Email == "minhanh@abc.local");

        var hasAdminLoginLog = await db.Set<SystemAuditLog>()
            .AnyAsync(l => l.UserId == adminUser.Id && l.Action == "AdminLogin");
        Assert.True(hasAdminLoginLog);

        var hasNormalLoginLog = await db.Set<SystemAuditLog>()
            .AnyAsync(l => l.UserId == normalUser.Id && (l.Action == "AdminLogin" || l.Action == "LoginSuccess"));
        Assert.False(hasNormalLoginLog);
    }

    private async Task<LoginResponse> LoginAsync(string username)
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: username,
            Password: IdentitySeed.DefaultPassword));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(data);
        return data;
    }

    private Task<HttpResponseMessage> GetMeAsync(string accessToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new global::System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        return client.GetAsync("/api/me");
    }

    private async Task SetUserStateAsync(string username, string status)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Set<User>()
            .Where(u => u.Username == username)
            .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.Status, status));
    }
}
