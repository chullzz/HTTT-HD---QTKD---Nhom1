using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Identity;

/// <summary>
/// Đăng ký service của module Identity (TASK-24, PB-07): băm mật khẩu, cấp token, xác thực JWT Bearer.
/// Chỉ có MỘT cách xác thực là JWT; không còn đăng nhập giả bằng header <c>X-Dev-User</c>.
/// </summary>
public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IWebHostEnvironment environment, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<RolePermissionAccess>();
        services.AddScoped<RoleManagement>();
        services.AddScoped<ManageUsers>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenService, TokenService>();

        var authorization = services.AddAuthorizationBuilder();
        foreach (var code in Permissions.All)
        {
            authorization.AddPolicy(code, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(AppClaimTypes.UserType, UserTypes.InternalUser)
                .RequireAssertion(context => PermissionClaim.Read(context.User).Contains(code)));
        }

        var jwtOptions = new JwtOptions();
        configuration.GetSection(JwtOptions.SectionName).Bind(jwtOptions);
        jwtOptions.Key = ResolveSigningKey(jwtOptions.Key, environment);

        services.Configure<JwtOptions>(opt =>
        {
            opt.Issuer = jwtOptions.Issuer;
            opt.Audience = jwtOptions.Audience;
            opt.Key = jwtOptions.Key;
            opt.AccessTokenLifetimeMinutes = jwtOptions.AccessTokenLifetimeMinutes;
            opt.RefreshTokenLifetimeDays = jwtOptions.RefreshTokenLifetimeDays;
        });

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.RequireHttpsMetadata = false;
                options.TokenValidationParameters = AuthSessionHelper.CreateTokenValidationParameters(jwtOptions);
                options.Events = new JwtBearerEvents { OnTokenValidated = ValidateSessionAsync };
            });

        return services;
    }

    /// <summary>
    /// Khóa ký JWT đọc từ cấu hình (<c>Jwt__Key</c>), không có giá trị mặc định trong source.
    /// Môi trường Development được tự sinh khóa ngẫu nhiên mỗi lần chạy (token cũ hết hiệu lực khi restart
    /// backend, frontend tự làm mới bằng refresh token). Môi trường khác bắt buộc phải cấu hình.
    /// </summary>
    private static string ResolveSigningKey(string? configuredKey, IWebHostEnvironment environment)
    {
        if (!string.IsNullOrWhiteSpace(configuredKey))
        {
            if (configuredKey.Length < JwtOptions.MinimumKeyLength)
            {
                throw new InvalidOperationException(
                    $"Jwt:Key phải dài ít nhất {JwtOptions.MinimumKeyLength} ký tự.");
            }

            return configuredKey;
        }

        if (environment.IsDevelopment())
        {
            return Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        }

        throw new InvalidOperationException(
            "Thiếu cấu hình Jwt:Key (biến môi trường Jwt__Key). Môi trường ngoài Development phải cung cấp khóa ký JWT.");
    }

    /// <summary>
    /// Chữ ký đúng và chưa hết hạn là chưa đủ: access token chỉ dùng được khi Phiên đăng nhập của nó còn hiệu lực
    /// (chưa đăng xuất, chưa bị thu hồi) và tài khoản không bị khóa. Nhờ vậy đăng xuất hoặc khóa tài khoản
    /// có tác dụng ngay, không phải chờ token hết hạn.
    /// </summary>
    private static async Task ValidateSessionAsync(TokenValidatedContext context)
    {
        if (context.Principal?.FindFirst(AppClaimTypes.UserType)?.Value != UserTypes.InternalUser
            || !context.Principal.HasClaim(claim => claim.Type == AppClaimTypes.Permissions))
        {
            context.Fail("Phiên đăng nhập cần được làm mới.");
            return;
        }

        var session = await AuthSessionHelper.FindActiveAccessSessionAsync(context, UserTypes.InternalUser);
        if (session is null || session.UserId is null)
        {
            context.Fail("Phiên đăng nhập không còn hiệu lực.");
            return;
        }

        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var cancellationToken = context.HttpContext.RequestAborted;
        var now = DateTimeOffset.UtcNow;

        var user = await db.Set<User>()
            .AsNoTracking()
            .Where(u => u.Id == session.UserId)
            .Select(u => new { u.Status, u.LockedUntil, u.MustChangePassword })
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null
            || UserStatuses.IsLocked(user.Status)
            || (user.LockedUntil.HasValue && user.LockedUntil.Value > now))
        {
            context.Fail("Tài khoản không khả dụng.");
            return;
        }

        // UC-24 A1: tài khoản đang dùng mật khẩu tạm chỉ được đổi mật khẩu, đăng xuất hoặc xem
        // thông tin phiên; mọi chức năng khác bị chặn cho tới khi đổi mật khẩu xong.
        if (user.MustChangePassword && !IsPasswordChangeRequest(context.Request.Path))
        {
            context.Fail("Bắt buộc đổi mật khẩu trước khi sử dụng chức năng khác.");
        }
    }

    private static bool IsPasswordChangeRequest(PathString path) =>
        path.StartsWithSegments("/api/v1/auth/change-password", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/api/v1/auth/logout", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/api/me", StringComparison.OrdinalIgnoreCase);
}
