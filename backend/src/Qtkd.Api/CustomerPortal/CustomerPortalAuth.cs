using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.CustomerPortal;

public record CustomerLoginResponse(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn,
    CustomerAccountSummary Account,
    bool RememberMe = false);

public record CustomerRefreshResponse(string AccessToken, string RefreshToken, int ExpiresIn, bool RememberMe = false);

public record CustomerLoginResult(
    CustomerLoginResponse? Response = null,
    int StatusCode = 200,
    string? ErrorCode = null,
    string? ErrorMessage = null);

/// <summary>
/// Đăng nhập, làm mới phiên và đăng xuất của Cổng khách hàng (UC-07.2 nhánh khách hàng, TASK-24.1).
/// Tách khỏi đăng nhập nhân viên vì email có thể trùng giữa <c>users</c> và <c>customer_accounts</c>;
/// Phiên đăng nhập vẫn dùng chung bảng <c>user_sessions</c> với <c>UserType = CustomerPortal</c>.
/// </summary>
public class CustomerPortalAuthService(
    AppDbContext db,
    IPasswordHasher passwordHasher,
    ITokenService tokenService)
{
    public async Task<CustomerLoginResult> LoginAsync(
        string? rawEmail,
        string? password,
        string? ipAddress,
        bool rememberMe = false,
        CancellationToken cancellationToken = default)
    {
        var email = rawEmail?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return new(
                StatusCode: StatusCodes.Status400BadRequest,
                ErrorCode: "customer_account.validation_failed",
                ErrorMessage: "Vui lòng nhập email và mật khẩu.");
        }

        var account = await db.Set<CustomerAccount>()
            .SingleOrDefaultAsync(a => a.Email == email, cancellationToken);

        if (account is null)
        {
            AddAuditLog(null, "CustomerLoginFailed", "CustomerAccount", Guid.Empty, email,
                "Đăng nhập Cổng khách hàng thất bại: email không tồn tại.", ipAddress);
            await db.SaveChangesAsync(cancellationToken);
            return InvalidCredentials();
        }

        var now = DateTimeOffset.UtcNow;

        if (!passwordHasher.VerifyHashedPassword(account.PasswordHash, password))
        {
            // Nếu tài khoản đang khóa hoặc tạm khóa mà nhập sai mật khẩu, trả 401 chung để tránh dò trạng thái khóa theo email.
            if (CustomerAccountStatuses.IsLocked(account.Status)
                || (account.LockedUntil.HasValue && account.LockedUntil.Value > now))
            {
                AddAuditLog(account.Id, "CustomerLoginFailed", "CustomerAccount", account.Id, account.Email,
                    "Đăng nhập Cổng khách hàng thất bại: sai mật khẩu khi tài khoản đang khóa.", ipAddress);
                await db.SaveChangesAsync(cancellationToken);
                return InvalidCredentials();
            }

            if (account.LockedUntil.HasValue)
            {
                account.LockedUntil = null;
                account.FailedLoginCount = 0;
            }

            var failedCount = account.FailedLoginCount;
            var lockedUntil = account.LockedUntil;
            if (AuthSessionHelper.RegisterFailedAttempt(ref failedCount, ref lockedUntil, now))
            {
                account.FailedLoginCount = failedCount;
                account.LockedUntil = lockedUntil;
                AddAuditLog(account.Id, "CustomerAccountTemporarilyLocked", "CustomerAccount", account.Id, account.Email,
                    "Tài khoản khách hàng bị tạm khóa 15 phút do nhập sai mật khẩu 5 lần liên tiếp.", ipAddress);
                await db.SaveChangesAsync(cancellationToken);

                return new(
                    StatusCode: StatusCodes.Status423Locked,
                    ErrorCode: "customer_account.temporarily_locked",
                    ErrorMessage: "Bạn đã nhập sai mật khẩu 5 lần liên tiếp. Tài khoản bị tạm khóa trong 15 phút.");
            }

            account.FailedLoginCount = failedCount;
            AddAuditLog(account.Id, "CustomerLoginFailed", "CustomerAccount", account.Id, account.Email,
                $"Đăng nhập Cổng khách hàng thất bại: sai mật khẩu (lần {account.FailedLoginCount}/5).", ipAddress);
            await db.SaveChangesAsync(cancellationToken);
            return InvalidCredentials();
        }

        if (CustomerAccountStatuses.IsLocked(account.Status))
        {
            return new(
                StatusCode: StatusCodes.Status403Forbidden,
                ErrorCode: "customer_account.locked",
                ErrorMessage: "Tài khoản đã bị khóa. Vui lòng liên hệ Bộ phận Kinh doanh.");
        }

        var currentLockedUntil = account.LockedUntil;
        var currentFailedCount = account.FailedLoginCount;
        if (!AuthSessionHelper.TryClearExpiredLock(ref currentLockedUntil, ref currentFailedCount, now, out var activeLockUntil))
        {
            return new(
                StatusCode: StatusCodes.Status423Locked,
                ErrorCode: "customer_account.temporarily_locked",
                ErrorMessage: $"Tài khoản đang bị tạm khóa đến {activeLockUntil.ToLocalTime():HH:mm:ss dd/MM/yyyy} " +
                              "do nhập sai mật khẩu quá 5 lần liên tiếp. Vui lòng thử lại sau.");
        }
        account.LockedUntil = currentLockedUntil;
        account.FailedLoginCount = currentFailedCount;

        if (!CustomerAccountStatuses.IsActive(account.Status))
        {
            return new(
                StatusCode: StatusCodes.Status403Forbidden,
                ErrorCode: "customer_account.pending_verification",
                ErrorMessage: "Tài khoản chưa xác thực email. Vui lòng mở đường dẫn trong email kích hoạt " +
                              "hoặc bấm \"Gửi lại email kích hoạt\".");
        }

        account.FailedLoginCount = 0;
        account.LockedUntil = null;
        account.UpdatedAt = now;

        var (accessToken, refreshToken, expiresIn) = AuthSessionHelper.IssueSession(
            db,
            tokenService,
            BuildCustomerClaims(account),
            UserTypes.CustomerPortal,
            userId: null,
            customerAccountId: account.Id,
            ipAddress,
            now,
            rememberMe);

        AddAuditLog(account.Id, "CustomerLogin", "CustomerAccount", account.Id, account.Email,
            $"Tài khoản khách hàng đăng nhập Cổng khách hàng ({account.ContactName}).", ipAddress);

        await db.SaveChangesAsync(cancellationToken);

        return new(new CustomerLoginResponse(
            accessToken,
            refreshToken,
            expiresIn,
            await CustomerAccountView.ToSummaryAsync(db, account, cancellationToken),
            rememberMe));
    }

    public async Task<(CustomerRefreshResponse? Response, string? ErrorCode, string? ErrorMessage)> RefreshAsync(
        string? refreshToken,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return (null, "customer_account.session_invalid", "Phiên làm việc không hợp lệ. Vui lòng đăng nhập lại.");
        }

        var refreshHash = tokenService.HashToken(refreshToken);
        var session = await db.Set<UserSession>()
            .SingleOrDefaultAsync(s => s.RefreshTokenHash == refreshHash, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        if (session is null || session.IsRevoked || session.ExpiresAt <= now
            || session.UserType != UserTypes.CustomerPortal || session.CustomerAccountId is null)
        {
            return (null, "customer_account.session_invalid", "Phiên làm việc không hợp lệ hoặc đã hết hạn. Vui lòng đăng nhập lại.");
        }

        var account = await db.Set<CustomerAccount>()
            .SingleOrDefaultAsync(a => a.Id == session.CustomerAccountId, cancellationToken);

        if (account is null || !CustomerAccountStatuses.IsActive(account.Status)
            || (account.LockedUntil.HasValue && account.LockedUntil.Value > now))
        {
            session.IsRevoked = true;
            await db.SaveChangesAsync(cancellationToken);
            return (null, "customer_account.not_available", "Tài khoản không khả dụng. Vui lòng liên hệ Bộ phận Kinh doanh.");
        }

        session.IsRevoked = true;
        var rememberMe = session.RememberMe;

        var (accessToken, newRefreshToken, expiresIn) = AuthSessionHelper.IssueSession(
            db,
            tokenService,
            BuildCustomerClaims(account),
            UserTypes.CustomerPortal,
            userId: null,
            customerAccountId: account.Id,
            ipAddress,
            now,
            rememberMe);

        await db.SaveChangesAsync(cancellationToken);

        return (new CustomerRefreshResponse(accessToken, newRefreshToken, expiresIn, rememberMe), null, null);
    }

    public async Task LogoutAsync(string? refreshToken, string? accessToken, CancellationToken cancellationToken, string? ipAddress = null)
    {
        UserSession? session = null;

        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            var refreshHash = tokenService.HashToken(refreshToken);
            session = await db.Set<UserSession>().SingleOrDefaultAsync(
                s => s.RefreshTokenHash == refreshHash && s.UserType == UserTypes.CustomerPortal,
                cancellationToken);
        }
        else if (!string.IsNullOrWhiteSpace(accessToken))
        {
            var accessHash = tokenService.HashToken(accessToken);
            session = await db.Set<UserSession>().SingleOrDefaultAsync(
                s => s.AccessTokenHash == accessHash && s.UserType == UserTypes.CustomerPortal,
                cancellationToken);
        }

        if (session is null || session.IsRevoked)
            return;

        session.IsRevoked = true;

        if (session.CustomerAccountId is { } accountId)
        {
            var email = await db.Set<CustomerAccount>()
                .Where(a => a.Id == accountId)
                .Select(a => a.Email)
                .SingleOrDefaultAsync(cancellationToken);

            AddAuditLog(accountId, "CustomerLogout", "CustomerAccount", accountId, email ?? accountId.ToString(),
                "Tài khoản khách hàng đăng xuất khỏi Cổng khách hàng.", ipAddress);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static List<Claim> BuildCustomerClaims(CustomerAccount account)
    {
        // Không đặt claim Phòng ban, Vai trò hay Quyền: Tài khoản khách hàng không dùng
        // Vai trò/Quyền của nhân viên (ADR 0010).
        var claims = new List<Claim>
        {
            new(AppClaimTypes.CustomerAccountId, account.Id.ToString()),
            new(AppClaimTypes.Email, account.Email),
            new(AppClaimTypes.FullName, account.ContactName),
            new(AppClaimTypes.UserType, UserTypes.CustomerPortal),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (account.CustomerId.HasValue)
        {
            claims.Add(new Claim(AppClaimTypes.CustomerId, account.CustomerId.Value.ToString()));
        }

        return claims;
    }

    private static CustomerLoginResult InvalidCredentials() => new(
        StatusCode: StatusCodes.Status401Unauthorized,
        ErrorCode: "customer_account.invalid_credentials",
        ErrorMessage: "Email hoặc mật khẩu không đúng.");

    private void AddAuditLog(
        Guid? customerAccountId,
        string action,
        string entityType,
        Guid entityId,
        string entityCode,
        string note,
        string? ipAddress) =>
        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            CustomerAccountId = customerAccountId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            EntityCode = entityCode,
            Note = note,
            IpAddress = ipAddress,
            CreatedAt = DateTimeOffset.UtcNow
        });
}
