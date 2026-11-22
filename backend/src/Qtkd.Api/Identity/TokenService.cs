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
    (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user);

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
            new("userType", "InternalUser")
        };

        if (!string.IsNullOrWhiteSpace(user.Username))
        {
            claims.Add(new Claim("username", user.Username));
        }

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

    public static string CreateTestToken(
        Guid userId,
        string fullName,
        string departmentCode,
        string roleCode,
        JwtOptions? customOptions = null)
    {
        var opts = customOptions ?? new JwtOptions();
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddHours(2);

        var claims = new List<Claim>
        {
            new(AppClaimTypes.UserId, userId.ToString()),
            new(AppClaimTypes.FullName, fullName),
            new(AppClaimTypes.DepartmentCode, departmentCode),
            new(AppClaimTypes.RoleCode, roleCode),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("userType", "InternalUser")
        };

        var signingCredentials = new SigningCredentials(
            opts.SecurityKey,
            SecurityAlgorithms.HmacSha256);

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = opts.Issuer,
            Audience = opts.Audience,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = signingCredentials
        };

        var handler = new JwtSecurityTokenHandler();
        var token = handler.CreateToken(tokenDescriptor);
        return handler.WriteToken(token);
    }
}
