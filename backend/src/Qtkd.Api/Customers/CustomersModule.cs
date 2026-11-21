namespace Qtkd.Api.Customers;

public static class CustomersModule
{
    public static IServiceCollection AddCustomersModule(this IServiceCollection services)
    {
        services.AddScoped<CreateCustomer>();
        services.AddScoped<CustomerOperations>();
        return services;
    }
}
