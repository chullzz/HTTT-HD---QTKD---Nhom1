using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Identity;

/// <summary>
/// Kiểm thử tích hợp Ghi nhớ đăng nhập (TASK-110, PB-68): <c>rememberMe</c> mặc định <c>false</c>,
/// thời hạn refresh token cấu hình qua <c>JwtOptions</c>, xoay vòng giữ nguyên lựa chọn ghi nhớ trên
/// <c>user_sessions</c>, và thu hồi phiên khi đăng xuất / khóa tài khoản / đổi mật khẩu với cả hai loại phiên.
/// </summary>
[Collection(ApiCollection.Name)]
public class RememberMeSessionTests(ApiFactory api)
{
    private const string PortalPassword = "KhachHang@123";
    private const string InternalNewPassword = "MatKhauMoi@123";
    private static int _userSeq = 9100;
    private static long _taxSeq = DateTimeOffset.UtcNow.Ticks % 900_000_000 + 100_000_000;

    private sealed record RegisterResult(Guid Id, string Status, bool EmailSent, string? ActivationUrl);
    private sealed record ResetPasswordResult(string TemporaryPassword);

    [Fact]
    public async Task Internal_login_defaults_remember_me_to_false_and_uses_standard_refresh_lifetime()
    {
        var user = await CreateInternalUserWithPasswordAsync();
        var client = api.CreateClient();

        // Gửi JSON không có trường rememberMe để kiểm tra mặc định false
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            usernameOrEmail = user.Username,
            password = InternalNewPassword
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        Assert.False(login.RememberMe);

        var session = await FindSessionByAccessTokenAsync(login.AccessToken);
        Assert.False(session.RememberMe);
        Assert.False(session.IsRevoked);
        Assert.InRange((session.ExpiresAt - session.CreatedAt).TotalDays, 6.99, 7.01);
    }

    [Fact]
    public async Task Internal_login_with_remember_me_true_uses_30_day_refresh_lifetime()
    {
        var user = await CreateInternalUserWithPasswordAsync();
        var client = api.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            UsernameOrEmail: user.Username!,
            Password: InternalNewPassword,
            RememberMe: true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        Assert.True(login.RememberMe);

        var session = await FindSessionByAccessTokenAsync(login.AccessToken);
        Assert.True(session.RememberMe);
        Assert.False(session.IsRevoked);
        Assert.InRange((session.ExpiresAt - session.CreatedAt).TotalDays, 29.99, 30.01);
    }

    [Fact]
    public async Task Customer_portal_login_defaults_remember_me_to_false_and_uses_standard_refresh_lifetime()
    {
        var (email, _) = await CreateActiveCustomerAccountAsync();
        var client = api.CreateClient();

        // Gửi JSON không có trường rememberMe để kiểm tra mặc định false
        var response = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/login", new
        {
            email,
            password = PortalPassword
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<CustomerLoginResponse>();
        Assert.NotNull(login);
        Assert.False(login.RememberMe);

        var session = await FindSessionByAccessTokenAsync(login.AccessToken);
        Assert.Equal(UserTypes.CustomerPortal, session.UserType);
        Assert.False(session.RememberMe);
        Assert.InRange((session.ExpiresAt - session.CreatedAt).TotalDays, 6.99, 7.01);
    }

    [Fact]
    public async Task Customer_portal_login_with_remember_me_true_uses_30_day_refresh_lifetime()
    {
        var (email, _) = await CreateActiveCustomerAccountAsync();
        var client = api.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/login",
            new CustomerLoginRequest(email, PortalPassword, RememberMe: true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<CustomerLoginResponse>();
        Assert.NotNull(login);
        Assert.True(login.RememberMe);

        var session = await FindSessionByAccessTokenAsync(login.AccessToken);
        Assert.Equal(UserTypes.CustomerPortal, session.UserType);
        Assert.True(session.RememberMe);
        Assert.InRange((session.ExpiresAt - session.CreatedAt).TotalDays, 29.99, 30.01);
    }

    [Fact]
    public async Task Remember_me_refresh_lifetime_is_configurable_via_jwt_options()
    {
        using var customApi = api.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Jwt:RefreshTokenLifetimeDays", "10");
            builder.UseSetting("Jwt:RememberMeRefreshTokenLifetimeDays", "45");
        });

        var client = customApi.CreateClient();
        var user = await CreateInternalUserWithPasswordAsync();
        var (customerEmail, _) = await CreateActiveCustomerAccountAsync();

        var internalStandard = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(user.Username!, InternalNewPassword, RememberMe: false)))
            .Content.ReadFromJsonAsync<LoginResponse>();
        var internalRemembered = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(user.Username!, InternalNewPassword, RememberMe: true)))
            .Content.ReadFromJsonAsync<LoginResponse>();
        var portalStandard = await (await client.PostAsJsonAsync("/api/v1/customer-portal/auth/login",
            new CustomerLoginRequest(customerEmail, PortalPassword, RememberMe: false)))
            .Content.ReadFromJsonAsync<CustomerLoginResponse>();
        var portalRemembered = await (await client.PostAsJsonAsync("/api/v1/customer-portal/auth/login",
            new CustomerLoginRequest(customerEmail, PortalPassword, RememberMe: true)))
            .Content.ReadFromJsonAsync<CustomerLoginResponse>();

        Assert.NotNull(internalStandard);
        Assert.NotNull(internalRemembered);
        Assert.NotNull(portalStandard);
        Assert.NotNull(portalRemembered);

        await AssertSessionLifetimeAsync(internalStandard.AccessToken, false, 10, UserTypes.InternalUser);
        await AssertSessionLifetimeAsync(internalRemembered.AccessToken, true, 45, UserTypes.InternalUser);
        await AssertSessionLifetimeAsync(portalStandard.AccessToken, false, 10, UserTypes.CustomerPortal);
        await AssertSessionLifetimeAsync(portalRemembered.AccessToken, true, 45, UserTypes.CustomerPortal);
    }

    [Theory]
    [InlineData(false, 7)]
    [InlineData(true, 30)]
    public async Task Internal_refresh_rotation_preserves_remember_me(bool rememberMe, int expectedDays)
    {
        var user = await CreateInternalUserWithPasswordAsync();
        var client = api.CreateClient();

        var login = await LoginInternalAsync(client, user.Username!, InternalNewPassword, rememberMe);
        var oldSession = await FindSessionByAccessTokenAsync(login.AccessToken);

        var refreshRes = await client.PostAsJsonAsync("/api/v1/auth/refresh-token",
            new RefreshTokenRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, refreshRes.StatusCode);
        var rotated = await refreshRes.Content.ReadFromJsonAsync<RefreshTokenResponse>();
        Assert.NotNull(rotated);
        Assert.Equal(rememberMe, rotated.RememberMe);

        var reloadedOld = await FindSessionByIdAsync(oldSession.Id);
        Assert.True(reloadedOld.IsRevoked);

        var newSession = await FindSessionByAccessTokenAsync(rotated.AccessToken);
        Assert.Equal(rememberMe, newSession.RememberMe);
        Assert.False(newSession.IsRevoked);
        Assert.InRange((newSession.ExpiresAt - newSession.CreatedAt).TotalDays, expectedDays - 0.01, expectedDays + 0.01);
    }

    [Theory]
    [InlineData(false, 7)]
    [InlineData(true, 30)]
    public async Task Customer_portal_refresh_rotation_preserves_remember_me(bool rememberMe, int expectedDays)
    {
        var (email, _) = await CreateActiveCustomerAccountAsync();
        var client = api.CreateClient();

        var login = await LoginPortalAsync(client, email, rememberMe);
        var oldSession = await FindSessionByAccessTokenAsync(login.AccessToken);

        var refreshRes = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/refresh-token",
            new CustomerRefreshRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, refreshRes.StatusCode);
        var rotated = await refreshRes.Content.ReadFromJsonAsync<CustomerRefreshResponse>();
        Assert.NotNull(rotated);
        Assert.Equal(rememberMe, rotated.RememberMe);

        var reloadedOld = await FindSessionByIdAsync(oldSession.Id);
        Assert.True(reloadedOld.IsRevoked);

        var newSession = await FindSessionByAccessTokenAsync(rotated.AccessToken);
        Assert.Equal(rememberMe, newSession.RememberMe);
        Assert.False(newSession.IsRevoked);
        Assert.InRange((newSession.ExpiresAt - newSession.CreatedAt).TotalDays, expectedDays - 0.01, expectedDays + 0.01);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Logout_revokes_internal_session_regardless_of_remember_me(bool rememberMe)
    {
        var user = await CreateInternalUserWithPasswordAsync();
        var client = api.CreateClient();

        var login = await LoginInternalAsync(client, user.Username!, InternalNewPassword, rememberMe);
        Assert.Equal(HttpStatusCode.OK, (await GetWithBearerAsync("/api/me", login.AccessToken)).StatusCode);

        var logout = await client.PostAsJsonAsync("/api/v1/auth/logout", new LogoutRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithBearerAsync("/api/me", login.AccessToken)).StatusCode);
        var refresh = await client.PostAsJsonAsync("/api/v1/auth/refresh-token",
            new RefreshTokenRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Logout_revokes_customer_portal_session_regardless_of_remember_me(bool rememberMe)
    {
        var (email, _) = await CreateActiveCustomerAccountAsync();
        var client = api.CreateClient();

        var login = await LoginPortalAsync(client, email, rememberMe);
        Assert.Equal(HttpStatusCode.OK, (await GetWithBearerAsync("/api/v1/customer-portal/me", login.AccessToken)).StatusCode);

        var logout = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/logout",
            new CustomerRefreshRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithBearerAsync("/api/v1/customer-portal/me", login.AccessToken)).StatusCode);
        var refresh = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/refresh-token",
            new CustomerRefreshRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Locking_internal_account_revokes_both_remembered_and_standard_sessions()
    {
        var user = await CreateInternalUserWithPasswordAsync();
        var client = api.CreateClient();

        var standard = await LoginInternalAsync(client, user.Username!, InternalNewPassword, rememberMe: false);
        var remembered = await LoginInternalAsync(client, user.Username!, InternalNewPassword, rememberMe: true);

        var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);
        var lockRes = await admin.PostAsJsonAsync($"/api/v1/users/{user.Id}/lock",
            new LockUserInput("Kiểm thử khóa tài khoản thu hồi cả hai loại phiên."));
        Assert.Equal(HttpStatusCode.OK, lockRes.StatusCode);

        var standardSession = await FindSessionByAccessTokenAsync(standard.AccessToken);
        var rememberedSession = await FindSessionByAccessTokenAsync(remembered.AccessToken);
        Assert.True(standardSession.IsRevoked);
        Assert.True(rememberedSession.IsRevoked);

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithBearerAsync("/api/me", standard.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithBearerAsync("/api/me", remembered.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh-token",
            new RefreshTokenRequest(standard.RefreshToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh-token",
            new RefreshTokenRequest(remembered.RefreshToken))).StatusCode);
    }

    [Fact]
    public async Task Locking_customer_account_rejects_both_remembered_and_standard_sessions()
    {
        var (email, accountId) = await CreateActiveCustomerAccountAsync();
        var client = api.CreateClient();

        var standard = await LoginPortalAsync(client, email, rememberMe: false);
        var remembered = await LoginPortalAsync(client, email, rememberMe: true);

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<CustomerAccount>()
                .Where(a => a.Id == accountId)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, CustomerAccountStatuses.Locked));
        }

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await GetWithBearerAsync("/api/v1/customer-portal/me", standard.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await GetWithBearerAsync("/api/v1/customer-portal/me", remembered.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/customer-portal/auth/refresh-token",
                new CustomerRefreshRequest(standard.RefreshToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/customer-portal/auth/refresh-token",
                new CustomerRefreshRequest(remembered.RefreshToken))).StatusCode);

        Assert.True((await FindSessionByAccessTokenAsync(standard.AccessToken)).IsRevoked);
        Assert.True((await FindSessionByAccessTokenAsync(remembered.AccessToken)).IsRevoked);
    }

    [Fact]
    public async Task Resetting_internal_password_revokes_both_remembered_and_standard_sessions()
    {
        var user = await CreateInternalUserWithPasswordAsync();
        var client = api.CreateClient();

        var standard = await LoginInternalAsync(client, user.Username!, InternalNewPassword, rememberMe: false);
        var remembered = await LoginInternalAsync(client, user.Username!, InternalNewPassword, rememberMe: true);

        var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);
        var resetRes = await admin.PostAsync($"/api/v1/users/{user.Id}/reset-password", null);
        Assert.Equal(HttpStatusCode.OK, resetRes.StatusCode);

        Assert.True((await FindSessionByAccessTokenAsync(standard.AccessToken)).IsRevoked);
        Assert.True((await FindSessionByAccessTokenAsync(remembered.AccessToken)).IsRevoked);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithBearerAsync("/api/me", standard.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithBearerAsync("/api/me", remembered.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh-token",
            new RefreshTokenRequest(standard.RefreshToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh-token",
            new RefreshTokenRequest(remembered.RefreshToken))).StatusCode);
    }

    [Fact]
    public async Task Change_password_keeps_current_session_and_revokes_other_sessions_of_both_types()
    {
        var user = await CreateInternalUserWithPasswordAsync();
        var client = api.CreateClient();

        var currentStandard = await LoginInternalAsync(client, user.Username!, InternalNewPassword, rememberMe: false);
        var otherRemembered = await LoginInternalAsync(client, user.Username!, InternalNewPassword, rememberMe: true);
        var otherStandard = await LoginInternalAsync(client, user.Username!, InternalNewPassword, rememberMe: false);

        const string updatedPassword = "MatKhauCapNhat@456";
        var currentClient = api.CreateClient();
        currentClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", currentStandard.AccessToken);
        var changeRes = await currentClient.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(InternalNewPassword, updatedPassword, updatedPassword));
        Assert.Equal(HttpStatusCode.OK, changeRes.StatusCode);

        // Phiên hiện tại vẫn dùng được; hai phiên còn lại (cả ghi nhớ và không ghi nhớ) đều bị thu hồi
        Assert.Equal(HttpStatusCode.OK, (await GetWithBearerAsync("/api/me", currentStandard.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithBearerAsync("/api/me", otherRemembered.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithBearerAsync("/api/me", otherStandard.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh-token",
            new RefreshTokenRequest(otherRemembered.RefreshToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh-token",
            new RefreshTokenRequest(otherStandard.RefreshToken))).StatusCode);

        // Đổi mật khẩu từ phiên ghi nhớ: giữ phiên hiện tại, thu hồi phiên ghi nhớ khác
        var rememberedCurrent = await LoginInternalAsync(client, user.Username!, updatedPassword, rememberMe: true);
        var rememberedOther = await LoginInternalAsync(client, user.Username!, updatedPassword, rememberMe: true);

        const string thirdPassword = "MatKhauThuBa@789";
        var rememberedClient = api.CreateClient();
        rememberedClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rememberedCurrent.AccessToken);
        var secondChangeRes = await rememberedClient.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(updatedPassword, thirdPassword, thirdPassword));
        Assert.Equal(HttpStatusCode.OK, secondChangeRes.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await GetWithBearerAsync("/api/me", rememberedCurrent.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithBearerAsync("/api/me", rememberedOther.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh-token",
            new RefreshTokenRequest(rememberedOther.RefreshToken))).StatusCode);
    }

    // ---------- Helpers ----------

    private async Task<UserDetails> CreateInternalUserWithPasswordAsync()
    {
        var seq = Interlocked.Increment(ref _userSeq);
        var admin = api.CreateClientAs(IdentitySeed.Users.Admin.Id);

        var createRes = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserInput(
            FullName: $"Nhân viên ghi nhớ {seq}",
            Email: $"remember-{seq}@abc.local",
            Username: $"remember_{seq}",
            Phone: "0901234567",
            DepartmentId: IdentitySeed.Departments.KinhDoanh.Id,
            RoleId: IdentitySeed.Roles.NhanVienKinhDoanh.Id,
            JobTitle: "Nhân viên"));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var user = await createRes.Content.ReadFromJsonAsync<UserDetails>();
        Assert.NotNull(user);

        var resetRes = await admin.PostAsync($"/api/v1/users/{user.Id}/reset-password", null);
        Assert.Equal(HttpStatusCode.OK, resetRes.StatusCode);
        var reset = await resetRes.Content.ReadFromJsonAsync<ResetPasswordResult>();
        Assert.NotNull(reset);

        var tempLogin = await LoginInternalAsync(api.CreateClient(), user.Username!, reset.TemporaryPassword, rememberMe: false);
        var userClient = api.CreateClient();
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tempLogin.AccessToken);
        var changeRes = await userClient.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest(reset.TemporaryPassword, InternalNewPassword, InternalNewPassword));
        Assert.Equal(HttpStatusCode.OK, changeRes.StatusCode);

        return user;
    }

    private async Task<(string Email, Guid AccountId)> CreateActiveCustomerAccountAsync()
    {
        var client = api.CreateClient();
        var email = $"remember-{Guid.NewGuid():N}@customer.local";
        var taxCode = Interlocked.Increment(ref _taxSeq).ToString().PadLeft(10, '0')[..10];

        var registerRes = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts",
            new RegisterCustomerAccountInput(
                Email: email,
                Password: PortalPassword,
                ConfirmPassword: PortalPassword,
                CompanyName: "Công ty Kiểm thử Ghi nhớ",
                TaxCode: taxCode,
                Phone: "0907654321",
                ContactName: "Người liên hệ thử nghiệm"));
        Assert.Equal(HttpStatusCode.Created, registerRes.StatusCode);
        var registered = await registerRes.Content.ReadFromJsonAsync<RegisterResult>();
        Assert.NotNull(registered?.ActivationUrl);

        var token = Uri.UnescapeDataString(registered.ActivationUrl.Split("token=")[1]);
        var activateRes = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(token));
        Assert.Equal(HttpStatusCode.OK, activateRes.StatusCode);

        return (email, registered.Id);
    }

    private static async Task<LoginResponse> LoginInternalAsync(
        HttpClient client,
        string username,
        string password,
        bool rememberMe)
    {
        var res = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, password, rememberMe));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var data = await res.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(data);
        return data;
    }

    private static async Task<CustomerLoginResponse> LoginPortalAsync(
        HttpClient client,
        string email,
        bool rememberMe)
    {
        var res = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/login",
            new CustomerLoginRequest(email, PortalPassword, rememberMe));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var data = await res.Content.ReadFromJsonAsync<CustomerLoginResponse>();
        Assert.NotNull(data);
        return data;
    }

    private Task<HttpResponseMessage> GetWithBearerAsync(string path, string accessToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client.GetAsync(path);
    }

    private async Task AssertSessionLifetimeAsync(
        string accessToken,
        bool expectedRememberMe,
        int expectedDays,
        string? expectedUserType = null)
    {
        var session = await FindSessionByAccessTokenAsync(accessToken);
        if (expectedUserType is not null)
        {
            Assert.Equal(expectedUserType, session.UserType);
        }

        Assert.Equal(expectedRememberMe, session.RememberMe);
        Assert.False(session.IsRevoked);
        Assert.InRange((session.ExpiresAt - session.CreatedAt).TotalDays, expectedDays - 0.01, expectedDays + 0.01);
    }

    private async Task<UserSession> FindSessionByAccessTokenAsync(string accessToken)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var hash = tokenService.HashToken(accessToken);
        return await db.Set<UserSession>().AsNoTracking().SingleAsync(s => s.AccessTokenHash == hash);
    }

    private async Task<UserSession> FindSessionByIdAsync(Guid sessionId)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<UserSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId);
    }
}
