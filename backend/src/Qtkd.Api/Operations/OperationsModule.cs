using Microsoft.Extensions.DependencyInjection.Extensions;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Operations;

public static class OperationsModule
{
    public static IServiceCollection AddOperationsModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IDevBusinessSeeder, OperationsDevSeed>();
        return services;
    }
}
