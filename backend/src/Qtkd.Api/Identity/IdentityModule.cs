using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Identity;

/// <summary>
/// Đăng ký service của module Identity (TASK-24, PB-07).
/// </summary>
public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IWebHostEnvironment environment, IConfiguration? configuration = null)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenService, TokenService>();

        var jwtOptions = new JwtOptions();
        if (configuration != null)
        {
            configuration.GetSection(JwtOptions.SectionName).Bind(jwtOptions);
        }
        services.Configure<JwtOptions>(opt =>
        {
            opt.Issuer = jwtOptions.Issuer;
            opt.Audience = jwtOptions.Audience;
            opt.Key = jwtOptions.Key;
            opt.AccessTokenLifetimeMinutes = jwtOptions.AccessTokenLifetimeMinutes;
            opt.RefreshTokenLifetimeDays = jwtOptions.RefreshTokenLifetimeDays;
        });

        var tokenValidationParams = new TokenValidationParameters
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

        if (environment.IsDevelopment())
        {
            // Trong môi trường Development:
            // Mặc định xác thực bằng JWT Bearer. Nếu request gửi kèm X-Dev-User (cho các test script e2e cũ),
            // PolicyScheme sẽ chuyển tiếp sang DevUserHandler.
            const string SmartScheme = "SmartAuth";

            services.AddAuthentication(options =>
            {
                options.DefaultScheme = SmartScheme;
                options.DefaultAuthenticateScheme = SmartScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddPolicyScheme(SmartScheme, "Bearer or DevUser", options =>
            {
                options.ForwardDefaultSelector = context =>
                {
                    if (context.Request.Headers.ContainsKey(DevUserAuthenticationHandler.HeaderName))
                    {
                        return DevUserAuthenticationHandler.SchemeName;
                    }
                    return JwtBearerDefaults.AuthenticationScheme;
                };
            })
            .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.RequireHttpsMetadata = false;
                options.SaveToken = true;
                options.TokenValidationParameters = tokenValidationParams;
            })
            .AddScheme<AuthenticationSchemeOptions, DevUserAuthenticationHandler>(
                DevUserAuthenticationHandler.SchemeName, configureOptions: null);
        }
        else
        {
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.RequireHttpsMetadata = false;
                options.SaveToken = true;
                options.TokenValidationParameters = tokenValidationParams;
            });
        }

        return services;
    }
}
