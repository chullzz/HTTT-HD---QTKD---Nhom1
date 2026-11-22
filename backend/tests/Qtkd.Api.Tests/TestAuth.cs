using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests;

/// <summary>
/// Đăng nhập cho test tích hợp. Khóa ký JWT của test nằm ở đây (thư mục tests/ nằm trong allowlist gitleaks),
/// còn backend thật đọc khóa từ cấu hình <c>Jwt__Key</c>.
/// </summary>
public static class TestAuth
{
    public const string JwtKey = "qtkd-test-only-signing-key-not-a-real-secret-0123456789";

    public static JwtOptions Options { get; } = new() { Key = JwtKey };

    /// <summary>
    /// Tạo token ký bằng khóa của test. <paramref name="notBefore"/> và <paramref name="expires"/> cho phép dựng
    /// token đã hết hạn.
    /// </summary>
    public static string CreateToken(
        Guid userId,
        string fullName,
        string departmentCode,
        string roleCode,
        DateTimeOffset? notBefore = null,
        DateTimeOffset? expires = null)
    {
        var now = DateTimeOffset.UtcNow;
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(
            [
                new Claim(AppClaimTypes.UserId, userId.ToString()),
                new Claim(AppClaimTypes.FullName, fullName),
                new Claim(AppClaimTypes.DepartmentCode, departmentCode),
                new Claim(AppClaimTypes.RoleCode, roleCode),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(AppClaimTypes.UserType, UserTypes.InternalUser)
            ]),
            Issuer = Options.Issuer,
            Audience = Options.Audience,
            NotBefore = (notBefore ?? now).UtcDateTime,
            Expires = (expires ?? now.AddHours(2)).UtcDateTime,
            SigningCredentials = new SigningCredentials(Options.SecurityKey, SecurityAlgorithms.HmacSha256)
        };

        var handler = new JwtSecurityTokenHandler();
        return handler.WriteToken(handler.CreateToken(descriptor));
    }

    /// <summary>
    /// Client đã đăng nhập với tư cách <paramref name="userId"/>: có token hợp lệ và một Phiên đăng nhập tương ứng
    /// trong database (token không có phiên thì bị từ chối, giống chạy thật). Id không có trong database
    /// nhận token nhưng không có phiên nên bị 401.
    /// </summary>
    public static HttpClient CreateClientAs(this WebApplicationFactory<Program> factory, Guid userId)
    {
        var client = factory.CreateClient();
        var user = IdentitySeed.Users.All.FirstOrDefault(u => u.Id == userId);
        var deptCode = user is null
            ? "KINH_DOANH"
            : IdentitySeed.Departments.All.FirstOrDefault(d => d.Id == user.DepartmentId)?.Code ?? "KINH_DOANH";
        var roleCode = user is null
            ? "NV_KINH_DOANH"
            : IdentitySeed.Roles.All.FirstOrDefault(r => r.Id == user.RoleId)?.Code ?? "NV_KINH_DOANH";

        var token = CreateToken(userId, user?.FullName ?? "Test User", deptCode, roleCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
            if (db.Set<User>().Any(u => u.Id == userId))
            {
                db.Add(new UserSession
                {
                    Id = Guid.NewGuid(),
                    UserType = UserTypes.InternalUser,
                    UserId = userId,
                    AccessTokenHash = tokenService.HashToken(token),
                    RefreshTokenHash = tokenService.HashToken(Guid.NewGuid().ToString()),
                    ExpiresAt = DateTimeOffset.UtcNow.AddHours(2)
                });
                db.SaveChanges();
            }
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
