using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.Identity;

/// <summary>
/// Bộ kiểm thử tự động cho chức năng Đăng nhập / Đăng xuất / JWT Session / Khóa tài khoản (TASK-24, PB-07).
/// </summary>
public class AuthTokenUnitTests
{
    private readonly JwtOptions _options = new();
    private readonly TokenService _tokenService;

    public AuthTokenUnitTests()
    {
        _tokenService = new TokenService(Options.Create(_options));
    }

    [Fact]
    public void Access_token_contains_all_required_user_claims()
    {
        var quocMinh = IdentitySeed.Users.QuocMinh;
        // Gán thủ công Department & Role để test độc lập
        quocMinh.Department = IdentitySeed.Departments.PhapChe;
        quocMinh.Role = IdentitySeed.Roles.NhanVienPhapChe;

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
        Assert.Equal("InternalUser", principal.FindFirstValue("userType"));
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
        Assert.Equal("QUAN_TRI_HE_THONG", result.User.RoleCode);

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
        var targetUser = "thitrang";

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
}
