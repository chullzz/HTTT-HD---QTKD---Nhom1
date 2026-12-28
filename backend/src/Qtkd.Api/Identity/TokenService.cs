using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Identity;

public interface ITokenService
{
    (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user, Guid? sessionId = null);

    /// <summary>Ký access token từ danh sách claim do module gọi tự dựng (ADR 0001).</summary>
    (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(IEnumerable<Claim> claims);

    (string Token, DateTimeOffset ExpiresAt) GenerateRefreshToken(bool rememberMe = false);

    string HashToken(string token);
}

public class TokenService(IOptions<JwtOptions> options) : ITokenService
{
    private readonly JwtOptions _jwtOptions = options.Value;

    public (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user, Guid? sessionId = null)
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

        if (sessionId.HasValue)
        {
            claims.Add(new Claim(AppClaimTypes.SessionId, sessionId.Value.ToString()));
        }

        return Sign(claims, now, expiresAt);
    }

    public (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(IEnumerable<Claim> claims)
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(_jwtOptions.AccessTokenLifetimeMinutes);
        return Sign([.. claims], now, expiresAt);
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

    public (string Token, DateTimeOffset ExpiresAt) GenerateRefreshToken(bool rememberMe = false)
    {
        var randomBytes = RandomNumberGenerator.GetBytes(64);
        var token = Convert.ToBase64String(randomBytes);
        var lifetimeDays = rememberMe
            ? _jwtOptions.RememberMeRefreshTokenLifetimeDays
            : _jwtOptions.RefreshTokenLifetimeDays;
        var expiresAt = DateTimeOffset.UtcNow.AddDays(lifetimeDays);
        return (token, expiresAt);
    }

    public string HashToken(string token)
    {
        var bytes = Encoding.UTF8.GetBytes(token);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash);
    }
}
