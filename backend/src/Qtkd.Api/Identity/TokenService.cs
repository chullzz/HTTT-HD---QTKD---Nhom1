using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Identity;

public interface ITokenService
{
    (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user);

    /// <summary>Access token cho Tài khoản khách hàng (Cổng khách hàng, TASK-24.1).</summary>
    (string Token, DateTimeOffset ExpiresAt) GenerateCustomerAccessToken(CustomerAccount account);

    (string Token, DateTimeOffset ExpiresAt) GenerateRefreshToken();

    string HashToken(string token);
}

public class TokenService(IOptions<JwtOptions> options) : ITokenService
{
    private readonly JwtOptions _jwtOptions = options.Value;

    public (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user)
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(_jwtOptions.AccessTokenLifetimeMinutes);

        var claims = new List<Claim>
        {
            new(AppClaimTypes.UserId, user.Id.ToString()),
            new(AppClaimTypes.FullName, user.FullName),
            new(AppClaimTypes.DepartmentCode, user.Department?.Code ?? string.Empty),
            new(AppClaimTypes.RoleCode, user.Role?.Code ?? string.Empty),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(AppClaimTypes.UserType, UserTypes.InternalUser),
            PermissionClaim.Create(user.Role?.Permissions ?? [])
        };

        if (!string.IsNullOrWhiteSpace(user.Username))
        {
            claims.Add(new Claim(AppClaimTypes.Username, user.Username));
        }

        return Sign(claims, now, expiresAt);
    }

    public (string Token, DateTimeOffset ExpiresAt) GenerateCustomerAccessToken(CustomerAccount account)
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(_jwtOptions.AccessTokenLifetimeMinutes);

        // Không đặt claim Phòng ban, Vai trò hay Quyền: Tài khoản khách hàng không dùng
        // Vai trò/Quyền của nhân viên (ADR 0009).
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

        return Sign(claims, now, expiresAt);
    }

    private (string Token, DateTimeOffset ExpiresAt) Sign(
        List<Claim> claims,
        DateTimeOffset now,
        DateTimeOffset expiresAt)
    {
        var signingCredentials = new SigningCredentials(
            _jwtOptions.SecurityKey,
            SecurityAlgorithms.HmacSha256);

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = _jwtOptions.Issuer,
            Audience = _jwtOptions.Audience,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = signingCredentials
        };

        var handler = new JwtSecurityTokenHandler();
        var token = handler.CreateToken(tokenDescriptor);
        return (handler.WriteToken(token), expiresAt);
    }

    public (string Token, DateTimeOffset ExpiresAt) GenerateRefreshToken()
    {
        var randomBytes = RandomNumberGenerator.GetBytes(64);
        var token = Convert.ToBase64String(randomBytes);
        var expiresAt = DateTimeOffset.UtcNow.AddDays(_jwtOptions.RefreshTokenLifetimeDays);
        return (token, expiresAt);
    }

    public string HashToken(string token)
    {
        var bytes = Encoding.UTF8.GetBytes(token);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash);
    }
}
