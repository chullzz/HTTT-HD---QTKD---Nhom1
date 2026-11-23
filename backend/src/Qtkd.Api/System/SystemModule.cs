namespace Qtkd.Api.System;

public static class SystemModule
{
    public static IServiceCollection AddSystemModule(this IServiceCollection services)
    {
        services.AddScoped<AuditLogInterceptor>();
        return services;
    }
}
