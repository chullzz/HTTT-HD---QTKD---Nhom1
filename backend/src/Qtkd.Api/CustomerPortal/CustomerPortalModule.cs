using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.CustomerPortal;

/// <summary>
/// Module Cổng khách hàng (TASK-24.1, ADR 0009): Tài khoản khách hàng dùng một cơ chế xác thực RIÊNG
/// (<see cref="AuthenticationScheme"/>) trên cùng khóa ký JWT, nên token của khách hàng không đi qua
/// được các endpoint nội bộ và ngược lại.
/// </summary>
public static class CustomerPortalModule
{
    public const string AuthenticationScheme = "CustomerPortal";
    internal const string ResolvedCustomerIdItemKey = "CustomerPortal.ResolvedCustomerId";

    public static IServiceCollection AddCustomerPortalModule(this IServiceCollection services)
    {
        services.AddScoped<ICurrentCustomer, HttpCurrentCustomer>();
        services.AddScoped<CustomerAccountRegistration>();
        services.AddScoped<CustomerPortalAuthService>();
        services.AddScoped<IActivationEmailSender, LoggingActivationEmailSender>();

        services.AddOptions<CustomerPortalOptions>()
            .BindConfiguration(CustomerPortalOptions.SectionName);

        services.AddAuthentication()
            .AddJwtBearer(AuthenticationScheme);

        services.AddOptions<JwtBearerOptions>(AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((options, jwtAccessor) =>
            {
                var jwt = jwtAccessor.Value;
                options.RequireHttpsMetadata = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = jwt.SecurityKey,
                    ClockSkew = TimeSpan.Zero
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = CustomerSessionValidation.ValidateAsync
                };
            });

        return services;
    }
}

/// <summary>
/// Access token của Cổng khách hàng chỉ dùng được khi Phiên đăng nhập còn hiệu lực và Tài khoản khách hàng
/// không bị khóa. Tương tự <c>IdentityModule.ValidateSessionAsync</c> nhưng cho loại chủ thể khách hàng.
/// </summary>
public static class CustomerSessionValidation
{
    public static async Task ValidateAsync(TokenValidatedContext context)
    {
        var principal = context.Principal;
        if (principal?.FindFirst(AppClaimTypes.UserType)?.Value != UserTypes.CustomerPortal
            || !Guid.TryParse(principal.FindFirst(AppClaimTypes.CustomerAccountId)?.Value, out var accountId))
        {
            context.Fail("Token không phải của Cổng khách hàng.");
            return;
        }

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

        if (session is null || session.IsRevoked || session.ExpiresAt <= now
            || session.UserType != UserTypes.CustomerPortal || session.CustomerAccountId != accountId)
        {
            context.Fail("Phiên đăng nhập không còn hiệu lực.");
            return;
        }

        var account = await db.Set<CustomerAccount>()
            .AsNoTracking()
            .Where(a => a.Id == accountId)
            .Select(a => new { a.Status, a.LockedUntil, a.CustomerId })
            .SingleOrDefaultAsync(cancellationToken);

        if (account is null
            || !CustomerAccountStatuses.IsActive(account.Status)
            || (account.LockedUntil.HasValue && account.LockedUntil.Value > now))
        {
            context.Fail("Tài khoản khách hàng không khả dụng.");
            return;
        }

        // Cập nhật liên kết Khách hàng trực tiếp từ DB để thao tác gắn/gỡ liên kết có hiệu lực ngay
        // mà không phải đợi JWT hết hạn 60 phút.
        context.HttpContext.Items[CustomerPortalModule.ResolvedCustomerIdItemKey] = account.CustomerId;
        if (principal.Identity is ClaimsIdentity identity)
        {
            foreach (var existing in identity.FindAll(AppClaimTypes.CustomerId).ToList())
            {
                identity.RemoveClaim(existing);
            }

            if (account.CustomerId.HasValue)
            {
                identity.AddClaim(new Claim(AppClaimTypes.CustomerId, account.CustomerId.Value.ToString()));
            }
        }
    }
}
