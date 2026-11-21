namespace Qtkd.Api.Pricing;

public static class PricingModule
{
    public static IServiceCollection AddPricingModule(this IServiceCollection services)
    {
        services.AddScoped<CatalogOperations>();
        return services;
    }
}
