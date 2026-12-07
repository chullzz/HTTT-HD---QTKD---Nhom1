using Microsoft.Extensions.DependencyInjection.Extensions;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Customers;

public static class CustomersModule
{
    public static IServiceCollection AddCustomersModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<CreateCustomer>();
        services.AddScoped<CustomerOperations>();
        services.AddScoped<SubmitServiceRegistration>();
        services.AddScoped<IDevBusinessSeeder, CustomerDevSeed>();
        return services;
    }
}
