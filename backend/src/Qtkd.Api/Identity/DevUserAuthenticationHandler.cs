using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Identity;

/// <summary>
/// Đăng nhập giả cho Sprint 1 (CHỈ đăng ký ở môi trường Development): đọc id người dùng từ header
/// <c>X-Dev-User</c> mà frontend gửi theo ô "Đang đóng vai". Sprint 2 thay bằng đăng nhập thật (PB-07).
/// </summary>
public sealed class DevUserAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    AppDbContext db)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "DevUser";
    public const string HeaderName = "X-Dev-User";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderName, out var headerValue))
        {
            return AuthenticateResult.NoResult();
        }

        if (!Guid.TryParse(headerValue, out var userId))
        {
            return AuthenticateResult.Fail($"Header {HeaderName} không phải id hợp lệ.");
        }

        var user = await db.Set<User>()
            .AsNoTracking()
            .Include(u => u.Department)
            .Include(u => u.Role)
            .SingleOrDefaultAsync(u => u.Id == userId, Context.RequestAborted);

        if (user is null)
        {
            return AuthenticateResult.Fail($"Không có người dùng {userId}.");
        }

        Claim[] claims =
        [
            new(AppClaimTypes.UserId, user.Id.ToString()),
            new(AppClaimTypes.FullName, user.FullName),
            new(AppClaimTypes.DepartmentCode, user.Department.Code),
            new(AppClaimTypes.RoleCode, user.Role.Code),
        ];
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }
}
