using Microsoft.Extensions.DependencyInjection.Extensions;
using QuestPDF.Infrastructure;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Operations;

public static class OperationsModule
{
    public static IServiceCollection AddOperationsModule(this IServiceCollection services)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ProductionReconciliationOperations>();
        services.AddScoped<ProductionValidationOperations>();
        services.AddScoped<IDevBusinessSeeder, OperationsDevSeed>();
        return services;
    }
}
