using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Identity;

/// <summary>
/// Các hàm dùng chung cho xác thực phiên JWT, khóa tạm 5 lần sai và xoay vòng <see cref="UserSession"/>
/// giữa <c>IdentityModule</c>/<c>AuthController</c> và <c>CustomerPortalModule</c>/<c>CustomerPortalAuthService</c>.
/// </summary>
public static class AuthSessionHelper
{
    public static TokenValidationParameters CreateTokenValidationParameters(JwtOptions jwtOptions) => new()
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtOptions.Issuer,
        ValidAudience = jwtOptions.Audience,
        IssuerSigningKey = jwtOptions.SecurityKey,
        ClockSkew = TimeSpan.Zero
    };

    public static async Task<UserSession?> FindActiveAccessSessionAsync(
        TokenValidatedContext context,
        string expectedUserType)
    {
        var authorization = context.Request.Headers.Authorization.ToString();
        var rawToken = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authorization["Bearer ".Length..].Trim()
            : string.Empty;

        var tokenService = context.HttpContext.RequestServices.GetRequiredService<ITokenService>();
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var cancellationToken = context.HttpContext.RequestAborted;

        var tokenHash = tokenService.HashToken(rawToken);
        var now = DateTimeOffset.UtcNow;

        var session = await db.Set<UserSession>()
            .AsNoTracking()
            .SingleOrDefaultAsync(s => s.AccessTokenHash == tokenHash, cancellationToken);

        if (session is null || session.IsRevoked || session.ExpiresAt <= now || session.UserType != expectedUserType)
        {
            return null;
        }

        return session;
    }

    public static (string AccessToken, string RefreshToken, int ExpiresInSeconds) IssueSession(
        AppDbContext db,
        ITokenService tokenService,
        IEnumerable<Claim> claims,
        string userType,
        Guid? userId,
        Guid? customerAccountId,
        string? ipAddress,
        DateTimeOffset now,
        bool rememberMe = false)
    {
        var (accessToken, accessExpiresAt) = tokenService.GenerateAccessToken(claims);
        var (refreshToken, refreshExpiresAt) = tokenService.GenerateRefreshToken(rememberMe);

        db.Add(new UserSession
        {
            Id = Guid.NewGuid(),
            UserType = userType,
            UserId = userId,
            CustomerAccountId = customerAccountId,
            AccessTokenHash = tokenService.HashToken(accessToken),
            RefreshTokenHash = tokenService.HashToken(refreshToken),
            IpAddress = ipAddress,
            IsRevoked = false,
            RememberMe = rememberMe,
            ExpiresAt = refreshExpiresAt,
            CreatedAt = now
        });

        return (accessToken, refreshToken, (int)(accessExpiresAt - now).TotalSeconds);
    }

    public static bool TryClearExpiredLock(ref DateTimeOffset? lockedUntil, ref int failedLoginCount, DateTimeOffset now, out DateTimeOffset activeLockUntil)
    {
        if (lockedUntil.HasValue)
        {
            if (lockedUntil.Value > now)
            {
                activeLockUntil = lockedUntil.Value;
                return false;
            }

            lockedUntil = null;
            failedLoginCount = 0;
        }

        activeLockUntil = default;
        return true;
    }

    public static bool RegisterFailedAttempt(ref int failedLoginCount, ref DateTimeOffset? lockedUntil, DateTimeOffset now)
    {
        failedLoginCount++;
        if (failedLoginCount >= AccountPolicy.MaxFailedLogins)
        {
            lockedUntil = now.AddMinutes(AccountPolicy.TemporaryLockMinutes);
            return true;
        }

        return false;
    }
}
