using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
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
    private const string MustChangePasswordItemKey = "Identity.MustChangePassword";

    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IWebHostEnvironment environment, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<RolePermissionAccess>();
        services.AddScoped<RoleManagement>();
        services.AddScoped<ManageUsers>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenService, TokenService>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, MustChangePasswordAuthorizationHandler>();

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

        if (jwtOptions.RefreshTokenLifetimeDays <= 0)
        {
            throw new InvalidOperationException("Jwt:RefreshTokenLifetimeDays phải lớn hơn 0.");
        }

        if (jwtOptions.RememberMeRefreshTokenLifetimeDays <= 0)
        {
            throw new InvalidOperationException("Jwt:RememberMeRefreshTokenLifetimeDays phải lớn hơn 0.");
        }

        services.Configure<JwtOptions>(opt =>
        {
            opt.Issuer = jwtOptions.Issuer;
            opt.Audience = jwtOptions.Audience;
            opt.Key = jwtOptions.Key;
            opt.AccessTokenLifetimeMinutes = jwtOptions.AccessTokenLifetimeMinutes;
            opt.RefreshTokenLifetimeDays = jwtOptions.RefreshTokenLifetimeDays;
            opt.RememberMeRefreshTokenLifetimeDays = jwtOptions.RememberMeRefreshTokenLifetimeDays;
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
        // thông tin phiên; mọi chức năng khác bị chặn với 403 để tránh frontend hiểu nhầm hết hạn token.
        if (user.MustChangePassword && !IsAllowedWithTemporaryPassword(context.Request.Path))
        {
            context.HttpContext.Items[MustChangePasswordItemKey] = true;
        }
    }

    /// <summary>
    /// Khi đang dùng mật khẩu tạm, người dùng chỉ được đổi mật khẩu, đăng xuất và xem thông tin phiên.
    /// </summary>
    private static bool IsAllowedWithTemporaryPassword(PathString path) =>
        path.StartsWithSegments("/api/v1/auth/change-password", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/api/v1/auth/logout", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/api/me", StringComparison.OrdinalIgnoreCase);

    private sealed class MustChangePasswordAuthorizationHandler : IAuthorizationMiddlewareResultHandler
    {
        private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

        public async Task HandleAsync(
            RequestDelegate next,
            HttpContext context,
            AuthorizationPolicy policy,
            PolicyAuthorizationResult authorizeResult)
        {
            if (!authorizeResult.Challenged
                && context.Items.ContainsKey(MustChangePasswordItemKey))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new
                {
                    status = StatusCodes.Status403Forbidden,
                    title = "Bắt buộc đổi mật khẩu",
                    detail = "Bạn đang dùng mật khẩu tạm. Vui lòng đổi mật khẩu trước khi sử dụng chức năng khác.",
                    code = "auth.must_change_password"
                }, context.RequestAborted);
                return;
            }

            await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
        }
    }
}
