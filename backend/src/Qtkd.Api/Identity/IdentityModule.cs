using Microsoft.AspNetCore.Authentication;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Identity;

/// <summary>
/// Đăng ký service của module Identity. Mỗi module có một file <c>XxxModule.cs</c> như thế này;
/// <c>Program.cs</c> chỉ gọi <c>AddXxxModule()</c>, nên các PR thêm module khác nhau không cùng sửa
/// một chỗ (TASK-01.4).
/// </summary>
public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IWebHostEnvironment environment)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();

        if (environment.IsDevelopment())
        {
            // Đăng nhập giả Sprint 1. Môi trường khác chưa có cách đăng nhập nào cho tới PB-07 (Sprint 2).
            services.AddAuthentication(DevUserAuthenticationHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, DevUserAuthenticationHandler>(
                    DevUserAuthenticationHandler.SchemeName, configureOptions: null);
        }
        else
        {
            services.AddAuthentication();
        }

        return services;
    }
}
