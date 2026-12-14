using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Identity;

/// <summary>
/// Kiểm thử Tài khoản khách hàng và Cổng khách hàng (TASK-24.1, PB-07): đăng ký, kích hoạt qua email,
/// liên kết 1:1 theo Mã số thuế, đăng nhập riêng và phạm vi dữ liệu theo phiên.
/// </summary>
[Collection(ApiCollection.Name)]
public class CustomerAccountTests(ApiFactory api)
{
    private const string Password = "KhachHang@123";
    private static long _taxCodeSequence = DateTimeOffset.UtcNow.Ticks % 1_000_000_000;

    private sealed record RegisterResponse(Guid Id, string Status, bool EmailSent, string? ActivationUrl);
    private sealed record ErrorResponse(int Status, string Title, string Code, Dictionary<string, string[]>? Errors);
    private sealed record ActivateResponse(CustomerAccountSummary Account);

    // ---------- Đăng ký và kích hoạt (UC-07.1) ----------

    [Fact]
    public async Task Register_with_missing_fields_reports_error_per_field_and_keeps_input()
    {
        var client = api.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts",
            new RegisterCustomerAccountInput(null, null, null, null, null, null, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.NotNull(error);
        Assert.Equal("customer_account.validation_failed", error.Code);
        Assert.NotNull(error.Errors);
        foreach (var field in new[] { "email", "password", "companyName", "taxCode", "phone", "contactName" })
        {
            Assert.True(error.Errors.ContainsKey(field), $"Thiếu lỗi cho trường '{field}'.");
        }
    }

    [Fact]
    public async Task Register_with_weak_password_and_bad_tax_code_reports_field_errors()
    {
        var client = api.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts",
            new RegisterCustomerAccountInput(
                Email: UniqueEmail(),
                Password: "abc",
                ConfirmPassword: "abc",
                CompanyName: "Công ty Thử Nghiệm",
                TaxCode: "123",
                Phone: "0901234567",
                ContactName: "Nguyễn Văn A"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.NotNull(error?.Errors);
        Assert.Contains("Mật khẩu", error.Errors["password"][0]);
        Assert.Contains("Mã số thuế", error.Errors["taxCode"][0]);
    }

    [Fact]
    public async Task Register_with_duplicate_email_is_rejected()
    {
        var client = api.CreateClient();
        var email = UniqueEmail();
        var first = await RegisterAsync(client, email, NextTaxCode());
        Assert.Equal(HttpStatusCode.Created, first.Response.StatusCode);

        var second = await RegisterAsync(client, email, NextTaxCode());

        Assert.Equal(HttpStatusCode.Conflict, second.Response.StatusCode);
        var error = await second.Response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("customer_account.email_exists", error?.Code);
    }

    [Fact]
    public async Task Register_with_tax_code_already_bound_is_rejected()
    {
        var client = api.CreateClient();
        var taxCode = NextTaxCode();
        var first = await RegisterAsync(client, UniqueEmail(), taxCode);
        Assert.Equal(HttpStatusCode.Created, first.Response.StatusCode);

        var second = await RegisterAsync(client, UniqueEmail(), taxCode);

        Assert.Equal(HttpStatusCode.Conflict, second.Response.StatusCode);
        var error = await second.Response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("customer_account.tax_code_exists", error?.Code);
    }

    [Fact]
    public async Task Register_creates_pending_account_and_returns_activation_link()
    {
        var client = api.CreateClient();
        var email = UniqueEmail();

        var (response, body) = await RegisterAsync(client, email, NextTaxCode());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(body);
        Assert.Equal(CustomerAccountStatuses.PendingVerification, body.Status);
        Assert.True(body.EmailSent);
        Assert.False(string.IsNullOrWhiteSpace(body.ActivationUrl));

        var account = await FindAccountAsync(email);
        Assert.NotNull(account);
        Assert.Equal(CustomerAccountStatuses.PendingVerification, account.Status);
        Assert.False(string.IsNullOrWhiteSpace(account.ActivationTokenHash));
        Assert.NotNull(account.ActivationExpiresAt);
        Assert.Null(account.CustomerId);
    }

    [Fact]
    public async Task Login_before_activation_is_rejected_and_allows_resending_email()
    {
        var client = api.CreateClient();
        var email = UniqueEmail();
        await RegisterAsync(client, email, NextTaxCode());

        var login = await LoginAsync(client, email, Password);

        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        var error = await login.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("customer_account.pending_verification", error?.Code);

        var resend = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/resend-activation",
            new ResendActivationRequest(email));
        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
    }

    [Fact]
    public async Task Activate_with_valid_token_makes_account_active_and_clears_token()
    {
        var client = api.CreateClient();
        var email = UniqueEmail();
        var (_, registered) = await RegisterAsync(client, email, NextTaxCode());

        var response = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(TokenFrom(registered!.ActivationUrl)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var activated = await response.Content.ReadFromJsonAsync<ActivateResponse>();
        Assert.Equal(CustomerAccountStatuses.Active, activated?.Account.Status);

        var account = await FindAccountAsync(email);
        Assert.Equal(CustomerAccountStatuses.Active, account!.Status);
        Assert.Null(account.ActivationTokenHash);
        Assert.Null(account.ActivationExpiresAt);
    }

    [Fact]
    public async Task Activate_with_unknown_token_is_rejected()
    {
        var client = api.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest("khong-phai-token"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("customer_account.activation_invalid", error?.Code);
    }

    [Fact]
    public async Task Resend_activation_rotates_token_and_invalidates_previous_link()
    {
        var client = api.CreateClient();
        var email = UniqueEmail();
        var (_, registered) = await RegisterAsync(client, email, NextTaxCode());
        var firstToken = TokenFrom(registered!.ActivationUrl);

        var resend = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/resend-activation",
            new ResendActivationRequest(email));
        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
        var resent = await resend.Content.ReadFromJsonAsync<RegisterResponse>();
        var secondToken = TokenFrom(resent!.ActivationUrl);

        Assert.NotEqual(firstToken, secondToken);

        var oldLink = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(firstToken));
        Assert.Equal(HttpStatusCode.BadRequest, oldLink.StatusCode);

        var newLink = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(secondToken));
        Assert.Equal(HttpStatusCode.OK, newLink.StatusCode);
    }

    [Fact]
    public async Task Activation_links_account_to_customer_by_tax_code()
    {
        var client = api.CreateClient();
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var email = UniqueEmail();
        var (_, registered) = await RegisterAsync(client, email, taxCode);

        var response = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(TokenFrom(registered!.ActivationUrl)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var activated = await response.Content.ReadFromJsonAsync<ActivateResponse>();
        Assert.Equal(customer.Id, activated?.Account.CustomerId);
        Assert.Equal(customer.Code, activated?.Account.CustomerCode);

        var account = await FindAccountAsync(email);
        Assert.Equal(customer.Id, account!.CustomerId);
    }

    // ---------- Mô hình tài khoản (khác tài khoản nhân viên) ----------

    [Fact]
    public async Task Customer_login_creates_customer_portal_session()
    {
        var client = api.CreateClient();
        var (email, _) = await CreateActiveAccountAsync();

        var login = await LoginAsync(client, email, Password);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var payload = await login.Content.ReadFromJsonAsync<CustomerLoginResponse>();
        Assert.NotNull(payload);
        Assert.Equal(email, payload.Account.Email);
        Assert.Equal(CustomerAccountStatuses.Active, payload.Account.Status);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var session = await db.Set<UserSession>().AsNoTracking()
            .SingleAsync(s => s.AccessTokenHash == tokenService.HashToken(payload.AccessToken));
        Assert.Equal(UserTypes.CustomerPortal, session.UserType);
        Assert.Equal(payload.Account.Id, session.CustomerAccountId);
        Assert.Null(session.UserId);
    }

    [Fact]
    public async Task Customer_token_cannot_call_internal_api()
    {
        var (email, _) = await CreateActiveAccountAsync();
        var login = await LoginAsync(api.CreateClient(), email, Password);
        var payload = await login.Content.ReadFromJsonAsync<CustomerLoginResponse>();

        var portal = PortalClient(payload!.AccessToken);
        var response = await portal.GetAsync("/api/v1/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Internal_token_cannot_call_customer_portal_api()
    {
        var internalClient = api.CreateClientAs(IdentitySeed.Users.Admin.Id);

        var response = await internalClient.GetAsync("/api/v1/customer-portal/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Unlinked_account_cannot_read_contracts_or_price_lists()
    {
        var (email, _) = await CreateActiveAccountAsync();
        var login = await LoginAsync(api.CreateClient(), email, Password);
        var payload = await login.Content.ReadFromJsonAsync<CustomerLoginResponse>();
        var portal = PortalClient(payload!.AccessToken);

        var contracts = await portal.GetAsync("/api/v1/customer-portal/contracts");
        var priceLists = await portal.GetAsync("/api/v1/customer-portal/price-lists");

        Assert.Equal(HttpStatusCode.Forbidden, contracts.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, priceLists.StatusCode);
        var error = await contracts.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("customer_portal.not_linked", error?.Code);
    }

    [Fact]
    public async Task Linked_account_sees_only_its_own_contracts()
    {
        var ownTaxCode = NextTaxCode();
        var ownCustomer = SeedCustomer(ownTaxCode);
        var otherCustomer = SeedCustomer(NextTaxCode());
        var ownContract = SeedContract(ownCustomer.Id);
        SeedSignedSession(ownContract.Id);
        var unsignedContract = SeedContract(ownCustomer.Id, ContractStatus.Approved);
        SeedContract(ownCustomer.Id, ContractStatus.Draft);
        SeedContract(ownCustomer.Id, ContractStatus.Cancelled);
        var otherContract = SeedContract(otherCustomer.Id);
        SeedSignedSession(otherContract.Id);

        var (email, _) = await CreateActiveAccountAsync(ownTaxCode);
        var login = await LoginAsync(api.CreateClient(), email, Password);
        var payload = await login.Content.ReadFromJsonAsync<CustomerLoginResponse>();
        var portal = PortalClient(payload!.AccessToken);

        // Bỏ qua tham số ?customerId= giả mạo, chỉ trả hợp đồng đã ký điện tử hoàn tất
        var response = await portal.GetAsync($"/api/v1/customer-portal/contracts?customerId={otherCustomer.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var contracts = await response.Content.ReadFromJsonAsync<List<ContractSummary>>();
        Assert.NotNull(contracts);
        var contract = Assert.Single(contracts);
        Assert.Equal(ownContract.Code, contract.Code);
        Assert.DoesNotContain(contracts, item => item.Code == otherContract.Code);
        Assert.DoesNotContain(contracts, item => item.Code == unsignedContract.Code);
    }

    [Fact]
    public async Task Locked_account_cannot_login()
    {
        var client = api.CreateClient();
        var (email, accountId) = await CreateActiveAccountAsync();
        await SetStatusAsync(accountId, CustomerAccountStatuses.Locked);

        var login = await LoginAsync(client, email, Password);

        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        var error = await login.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("customer_account.locked", error?.Code);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_account_temporarily()
    {
        var client = api.CreateClient();
        var (email, _) = await CreateActiveAccountAsync();

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var response = await LoginAsync(client, email, "SaiMatKhau@1");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        var fifth = await LoginAsync(client, email, "SaiMatKhau@1");
        Assert.Equal((HttpStatusCode)423, fifth.StatusCode);

        var correct = await LoginAsync(client, email, Password);
        Assert.Equal((HttpStatusCode)423, correct.StatusCode);
    }

    [Fact]
    public async Task Refresh_rotates_customer_session()
    {
        var client = api.CreateClient();
        var (email, _) = await CreateActiveAccountAsync();
        var login = await (await LoginAsync(client, email, Password))
            .Content.ReadFromJsonAsync<CustomerLoginResponse>();
        Assert.NotNull(login);

        var refresh = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/refresh-token",
            new CustomerRefreshRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var rotated = await refresh.Content.ReadFromJsonAsync<CustomerRefreshResponse>();
        Assert.NotNull(rotated);
        Assert.NotEqual(login.AccessToken, rotated.AccessToken);
        Assert.NotEqual(login.RefreshToken, rotated.RefreshToken);

        Assert.Equal(HttpStatusCode.OK,
            (await PortalClient(rotated.AccessToken).GetAsync("/api/v1/customer-portal/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await PortalClient(login.AccessToken).GetAsync("/api/v1/customer-portal/me")).StatusCode);

        var reuseOld = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/refresh-token",
            new CustomerRefreshRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, reuseOld.StatusCode);
    }

    [Fact]
    public async Task Refresh_is_rejected_when_account_is_no_longer_active()
    {
        var client = api.CreateClient();
        var (email, accountId) = await CreateActiveAccountAsync();
        var login = await (await LoginAsync(client, email, Password))
            .Content.ReadFromJsonAsync<CustomerLoginResponse>();
        Assert.NotNull(login);

        await SetStatusAsync(accountId, CustomerAccountStatuses.PendingVerification);

        var refresh = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/refresh-token",
            new CustomerRefreshRequest(login.RefreshToken));

        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        var error = await refresh.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("customer_account.not_available", error?.Code);
    }

    [Fact]
    public async Task Access_token_is_rejected_when_account_is_no_longer_active()
    {
        var client = api.CreateClient();
        var (email, accountId) = await CreateActiveAccountAsync();
        var login = await (await LoginAsync(client, email, Password))
            .Content.ReadFromJsonAsync<CustomerLoginResponse>();
        Assert.NotNull(login);
        var portal = PortalClient(login.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await portal.GetAsync("/api/v1/customer-portal/me")).StatusCode);

        await SetStatusAsync(accountId, CustomerAccountStatuses.PendingVerification);

        Assert.Equal(HttpStatusCode.Unauthorized, (await portal.GetAsync("/api/v1/customer-portal/me")).StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_customer_session_immediately()
    {
        var client = api.CreateClient();
        var (email, _) = await CreateActiveAccountAsync();
        var login = await (await LoginAsync(client, email, Password))
            .Content.ReadFromJsonAsync<CustomerLoginResponse>();
        Assert.NotNull(login);

        var portal = PortalClient(login.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await portal.GetAsync("/api/v1/customer-portal/me")).StatusCode);

        var logout = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/logout",
            new CustomerRefreshRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await portal.GetAsync("/api/v1/customer-portal/me")).StatusCode);
        var refreshAfterLogout = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/refresh-token",
            new CustomerRefreshRequest(login.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterLogout.StatusCode);
    }

    [Fact]
    public async Task Linked_customer_takes_effect_immediately_without_relogin()
    {
        var taxCode = NextTaxCode();
        var (email, accountId) = await CreateActiveAccountAsync(taxCode);
        var login = await (await LoginAsync(api.CreateClient(), email, Password))
            .Content.ReadFromJsonAsync<CustomerLoginResponse>();
        var portal = PortalClient(login!.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await portal.GetAsync("/api/v1/customer-portal/contracts")).StatusCode);

        var customer = SeedCustomer(taxCode);
        var contract = SeedContract(customer.Id);
        SeedSignedSession(contract.Id);
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.Set<CustomerAccount>().SingleAsync(a => a.Id == accountId);
            account.CustomerId = customer.Id;
            await db.SaveChangesAsync();
        }

        var contractsResponse = await portal.GetAsync("/api/v1/customer-portal/contracts");
        Assert.Equal(HttpStatusCode.OK, contractsResponse.StatusCode);
        var contracts = await contractsResponse.Content.ReadFromJsonAsync<List<ContractSummary>>();
        Assert.Equal(contract.Code, Assert.Single(contracts!).Code);

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.Set<CustomerAccount>().SingleAsync(a => a.Id == accountId);
            account.CustomerId = null;
            await db.SaveChangesAsync();
        }

        var afterUnlink = await portal.GetAsync("/api/v1/customer-portal/contracts");
        Assert.Equal(HttpStatusCode.Forbidden, afterUnlink.StatusCode);
    }

    [Fact]
    public async Task Customer_account_audit_logs_exclude_sensitive_security_columns()
    {
        var client = api.CreateClient();
        var email = UniqueEmail();
        await RegisterAsync(client, email, NextTaxCode());

        var resend = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/resend-activation",
            new ResendActivationRequest(email));
        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
        var resent = await resend.Content.ReadFromJsonAsync<RegisterResponse>();

        var activate = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(TokenFrom(resent!.ActivationUrl)));
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);

        var account = await FindAccountAsync(email);
        Assert.NotNull(account);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logs = await db.Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.EntityType == "CustomerAccount" && l.EntityId == account.Id && l.ChangesJson != null)
            .ToListAsync();

        Assert.All(logs, log =>
        {
            Assert.DoesNotContain("activationTokenHash", log.ChangesJson!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("activationExpiresAt", log.ChangesJson!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("failedLoginCount", log.ChangesJson!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("lockedUntil", log.ChangesJson!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("passwordHash", log.ChangesJson!, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task Linked_account_views_only_own_active_price_lists()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var otherCustomer = SeedCustomer(NextTaxCode());

        var ownActive = SeedPriceList(customer.Id, "Active");
        SeedPriceList(customer.Id, "Draft");
        SeedPriceList(otherCustomer.Id, "Active");

        var (email, _) = await CreateActiveAccountAsync(taxCode);
        var login = await (await LoginAsync(api.CreateClient(), email, Password))
            .Content.ReadFromJsonAsync<CustomerLoginResponse>();
        var portal = PortalClient(login!.AccessToken);

        var response = await portal.GetAsync("/api/v1/customer-portal/price-lists");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var list = await response.Content.ReadFromJsonAsync<List<PriceListSummary>>();
        Assert.NotNull(list);
        Assert.Equal(ownActive.Code, Assert.Single(list!).Code);
    }

    [Fact]
    public async Task Same_email_in_users_and_customer_accounts_logs_in_independently()
    {
        var internalUser = IdentitySeed.Users.MinhAnh;
        var client = api.CreateClient();

        // Đăng ký Tài khoản khách hàng trùng email với nhân viên nội bộ MinhAnh
        var (_, registered) = await RegisterAsync(client, internalUser.Email, NextTaxCode());
        var activate = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(TokenFrom(registered!.ActivationUrl)));
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);

        // Đăng nhập Cổng khách hàng thành công bằng mật khẩu khách hàng
        var portalLogin = await LoginAsync(client, internalUser.Email, Password);
        Assert.Equal(HttpStatusCode.OK, portalLogin.StatusCode);
        var portalBody = await portalLogin.Content.ReadFromJsonAsync<CustomerLoginResponse>();
        Assert.NotNull(portalBody);

        // Đăng nhập nội bộ vẫn độc lập, dùng mật khẩu nội bộ của IdentitySeed
        var internalLogin = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(internalUser.Email, IdentitySeed.DefaultPassword));
        Assert.Equal(HttpStatusCode.OK, internalLogin.StatusCode);
        var internalBody = await internalLogin.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(internalBody);

        // Token mỗi cổng chỉ dùng được đúng cổng của mình
        Assert.Equal(HttpStatusCode.OK,
            (await PortalClient(portalBody!.AccessToken).GetAsync("/api/v1/customer-portal/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await PortalClient(internalBody!.AccessToken).GetAsync("/api/v1/customer-portal/me")).StatusCode);
    }

    [Fact]
    public async Task Expired_activation_token_is_rejected()
    {
        var client = api.CreateClient();
        var email = UniqueEmail();
        var (_, registered) = await RegisterAsync(client, email, NextTaxCode());
        var token = TokenFrom(registered!.ActivationUrl);

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.Set<CustomerAccount>().SingleAsync(a => a.Email == email);
            account.ActivationExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-5);
            await db.SaveChangesAsync();
        }

        var activate = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(token));
        Assert.Equal(HttpStatusCode.BadRequest, activate.StatusCode);
        var error = await activate.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("customer_account.activation_invalid", error?.Code);
    }

    [Fact]
    public async Task Resend_activation_returns_ok_uniformly_without_leaking_account_state()
    {
        var client = api.CreateClient();

        // Email không tồn tại -> vẫn 200 OK, không lộ email tồn tại hay không
        var unknown = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/resend-activation",
            new ResendActivationRequest(UniqueEmail()));
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);

        // Email đã kích hoạt -> vẫn 200 OK
        var (activeEmail, _) = await CreateActiveAccountAsync();
        var alreadyActive = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/resend-activation",
            new ResendActivationRequest(activeEmail));
        Assert.Equal(HttpStatusCode.OK, alreadyActive.StatusCode);

        // Email sai định dạng -> 400 BadRequest
        var invalid = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/resend-activation",
            new ResendActivationRequest("not-an-email"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Register_validates_confirm_password_email_and_phone_formats()
    {
        var client = api.CreateClient();

        var mismatch = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts",
            new RegisterCustomerAccountInput(
                Email: "invalid-email",
                Password: "abc",
                ConfirmPassword: "xyz",
                CompanyName: "Công ty TNHH ABC",
                TaxCode: NextTaxCode(),
                Phone: "abc-phone",
                ContactName: "Nguyễn Văn An"));

        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
        var error = await mismatch.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.NotNull(error?.Errors);
        Assert.True(error!.Errors!.ContainsKey("email"));
        Assert.True(error.Errors.ContainsKey("password"));
        Assert.True(error.Errors.ContainsKey("confirmPassword"));
        Assert.True(error.Errors.ContainsKey("phone"));

        var emptyConfirm = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts",
            new RegisterCustomerAccountInput(
                Email: UniqueEmail(),
                Password: Password,
                ConfirmPassword: "",
                CompanyName: "Công ty TNHH ABC",
                TaxCode: NextTaxCode(),
                Phone: "0901234567",
                ContactName: "Nguyễn Văn An"));

        Assert.Equal(HttpStatusCode.BadRequest, emptyConfirm.StatusCode);
        var emptyConfirmError = await emptyConfirm.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.True(emptyConfirmError?.Errors?.ContainsKey("confirmPassword"));
    }

    [Fact]
    public async Task Register_when_email_sender_fails_still_creates_pending_account_with_email_sent_false()
    {
        using var failingFactory = api.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.AddSingleton<IActivationEmailSender, FailingActivationEmailSender>()));
        var client = failingFactory.CreateClient();
        var email = UniqueEmail();

        var (response, body) = await RegisterAsync(client, email, NextTaxCode());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(body);
        Assert.Equal(CustomerAccountStatuses.PendingVerification, body!.Status);
        Assert.False(body.EmailSent);

        var account = await FindAccountAsync(email);
        Assert.NotNull(account);
        Assert.Equal(CustomerAccountStatuses.PendingVerification, account!.Status);
    }

    [Fact]
    public async Task Activate_keeps_customer_id_null_when_customer_is_already_linked_to_another_account()
    {
        var taxCode = NextTaxCode();
        var customer = SeedCustomer(taxCode);
        var (_, firstAccountId) = await CreateActiveAccountAsync(taxCode);

        // Tạo tài khoản thứ 2 dùng Email khác nhưng có CustomerId null, sau đó kích hoạt cho cùng MST
        var client = api.CreateClient();
        var secondEmail = UniqueEmail();
        var (_, registered) = await RegisterAsync(client, secondEmail, NextTaxCode());
        var token = TokenFrom(registered!.ActivationUrl);

        // Gán lại TaxCode của tài khoản thứ 2 trùng với customer đã liên kết tài khoản thứ 1
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var second = await db.Set<CustomerAccount>().SingleAsync(a => a.Email == secondEmail);
            second.TaxCode = taxCode;
            await db.SaveChangesAsync();
        }

        var activate = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(token));
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);

        var reloaded = await FindAccountAsync(secondEmail);
        Assert.NotNull(reloaded);
        Assert.Equal(CustomerAccountStatuses.Active, reloaded!.Status);
        Assert.Null(reloaded.CustomerId);

        // Tài khoản đầu tiên vẫn giữ liên kết 1:1 với customer
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var first = await db.Set<CustomerAccount>().AsNoTracking().SingleAsync(a => a.Id == firstAccountId);
            Assert.Equal(customer.Id, first.CustomerId);
        }
    }

    [Fact]
    public async Task Login_with_non_existent_email_returns_generic_unauthorized()
    {
        var client = api.CreateClient();
        var response = await LoginAsync(client, UniqueEmail(), Password);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("customer_account.invalid_credentials", error?.Code);
    }

    [Fact]
    public async Task Expired_temporary_lock_resets_failed_login_count_and_allows_login()
    {
        var client = api.CreateClient();
        var (email, accountId) = await CreateActiveAccountAsync();

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.Set<CustomerAccount>().SingleAsync(a => a.Id == accountId);
            account.FailedLoginCount = AccountPolicy.MaxFailedLogins;
            account.LockedUntil = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        var login = await LoginAsync(client, email, Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var updated = await FindAccountAsync(email);
        Assert.NotNull(updated);
        Assert.Equal(0, updated!.FailedLoginCount);
        Assert.Null(updated.LockedUntil);
    }

    [Fact]
    public async Task Login_failed_temp_lock_success_and_logout_write_audit_logs()
    {
        var client = api.CreateClient();
        var (email, accountId) = await CreateActiveAccountAsync();

        // 4 lần sai + 1 lần thứ 5 gây tạm khóa
        for (var i = 0; i < AccountPolicy.MaxFailedLogins; i++)
        {
            await LoginAsync(client, email, "SaiMatKhau@1");
        }

        // Hết hạn tạm khóa -> đăng nhập thành công -> đăng xuất
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.Set<CustomerAccount>().SingleAsync(a => a.Id == accountId);
            account.LockedUntil = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        var loginRes = await LoginAsync(client, email, Password);
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var loginBody = await loginRes.Content.ReadFromJsonAsync<CustomerLoginResponse>();

        var logoutRes = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/logout",
            new CustomerRefreshRequest(loginBody!.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, logoutRes.StatusCode);

        // Gọi logout lần nữa với cùng refresh token đã thu hồi -> không ghi thừa CustomerLogout
        await client.PostAsJsonAsync("/api/v1/customer-portal/auth/logout",
            new CustomerRefreshRequest(loginBody.RefreshToken));

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var logs = await db.Set<SystemAuditLog>().AsNoTracking()
                .Where(l => l.CustomerAccountId == accountId)
                .ToListAsync();

            Assert.Equal(4, logs.Count(l => l.Action == "CustomerLoginFailed"));
            Assert.Single(logs, l => l.Action == "CustomerAccountTemporarilyLocked");
            Assert.Single(logs, l => l.Action == "CustomerLogin");
            Assert.Single(logs, l => l.Action == "CustomerLogout");
        }
    }

    private sealed class FailingActivationEmailSender : IActivationEmailSender
    {
        public Task<ActivationEmailResult> SendAsync(
            string email,
            string contactName,
            string activationUrl,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException("SMTP server unavailable");
    }

    // ---------- Helper ----------

    private sealed record ContractSummary(Guid Id, string Code, string Name, string Status);

    private sealed record PriceListSummary(Guid Id, string Code, int VersionNumber);

    private PriceList SeedPriceList(Guid customerId, string status)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var documentTypeId = db.Set<DocumentType>().Select(d => d.Id).First();
        var priceList = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = $"BG-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            CustomerId = customerId,
            DocumentTypeId = documentTypeId,
            VersionNumber = 1,
            EffectiveFrom = DateTimeOffset.UtcNow.AddDays(-1),
            EffectiveTo = DateTimeOffset.UtcNow.AddDays(30),
            Status = status,
            CreatedBy = IdentitySeed.Users.Admin.Id
        };
        db.Add(priceList);
        db.SaveChanges();
        return priceList;
    }

    private static string UniqueEmail() => $"kh-{Guid.NewGuid():N}@example.com";

    private static string NextTaxCode()
    {
        var sequence = Interlocked.Increment(ref _taxCodeSequence) % 1_000_000_000;
        return (9_000_000_000 + sequence).ToString();
    }

    private static string TokenFrom(string? activationUrl)
    {
        Assert.False(string.IsNullOrWhiteSpace(activationUrl));
        const string marker = "token=";
        var index = activationUrl!.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(index >= 0, $"Đường dẫn kích hoạt thiếu tham số token: {activationUrl}");
        return Uri.UnescapeDataString(activationUrl[(index + marker.Length)..]);
    }

    private static async Task<(HttpResponseMessage Response, RegisterResponse? Body)> RegisterAsync(
        HttpClient client,
        string email,
        string taxCode)
    {
        var response = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts",
            new RegisterCustomerAccountInput(
                Email: email,
                Password: Password,
                ConfirmPassword: Password,
                CompanyName: "Công ty TNHH Thử Nghiệm",
                TaxCode: taxCode,
                Phone: "0901234567",
                ContactName: "Nguyễn Văn A"));
        var body = response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<RegisterResponse>()
            : null;
        return (response, body);
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/v1/customer-portal/auth/login",
            new CustomerLoginRequest(email, password));

    private HttpClient PortalClient(string accessToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    /// <summary>Tạo tài khoản đã kích hoạt; trả về email và id tài khoản.</summary>
    private async Task<(string Email, Guid AccountId)> CreateActiveAccountAsync(string? taxCode = null)
    {
        var client = api.CreateClient();
        var email = UniqueEmail();
        var (_, registered) = await RegisterAsync(client, email, taxCode ?? NextTaxCode());
        var activation = await client.PostAsJsonAsync("/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(TokenFrom(registered!.ActivationUrl)));
        activation.EnsureSuccessStatusCode();
        return (email, registered.Id);
    }

    private Customer SeedCustomer(string taxCode)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            Name = "Khách hàng " + taxCode,
            TaxCode = taxCode,
            Address = "TP. Hồ Chí Minh",
            Representative = "Nguyễn Văn Đại Diện",
            ContactPerson = "Nguyễn Văn Liên Hệ",
            Phone = "0901234567"
        };
        db.Add(customer);
        db.SaveChanges();
        return customer;
    }

    private Contract SeedContract(Guid customerId, ContractStatus status = ContractStatus.Active)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"HD-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            CustomerId = customerId,
            DocumentTypeId = Guid.NewGuid(),
            Name = "Hợp đồng thử nghiệm",
            Status = status,
            CreatedBy = IdentitySeed.Users.Admin.Id
        };
        db.Add(contract);
        db.SaveChanges();
        return contract;
    }

    private void SeedSignedSession(Guid contractId)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Add(new EsignSession
        {
            Id = Guid.NewGuid(),
            DocumentType = "Contract",
            DocumentId = contractId,
            PdfFilePath = "2026-12/signed-contract.pdf",
            PdfHash = new string('b', 64),
            IdempotencyKey = Guid.NewGuid().ToString(),
            Status = "Signed",
            SignRounds = "[]",
            CreatedBy = IdentitySeed.Users.Admin.Id
        });
        db.SaveChanges();
    }

    private async Task<CustomerAccount?> FindAccountAsync(string email)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<CustomerAccount>().AsNoTracking().SingleOrDefaultAsync(a => a.Email == email);
    }

    private async Task SetStatusAsync(Guid accountId, string status)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.Set<CustomerAccount>().SingleAsync(a => a.Id == accountId);
        account.Status = status;
        await db.SaveChangesAsync();
    }
}
