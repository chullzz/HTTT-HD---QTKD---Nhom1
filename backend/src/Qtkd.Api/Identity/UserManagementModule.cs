namespace Qtkd.Api.Identity;

/// <summary>Đăng ký service quản lý Người dùng nội bộ (UC-08, TASK-25).</summary>
public static class UserManagementModule
{
    public static IServiceCollection AddUserManagementModule(this IServiceCollection services)
    {
        services.AddScoped<ManageUsers>();
        return services;
    }
}
