using Microsoft.Extensions.DependencyInjection.Extensions;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;

namespace Qtkd.Api.Billing;

public static class BillingModule
{
    public static IServiceCollection AddBillingModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<PaymentSheetOperations>();
        services.AddScoped<ISigningDocumentHandler, PaymentSheetSigningDocumentHandler>();
        services.AddScoped<IDevBusinessSeeder, BillingDevSeed>();
        return services;
    }
}
