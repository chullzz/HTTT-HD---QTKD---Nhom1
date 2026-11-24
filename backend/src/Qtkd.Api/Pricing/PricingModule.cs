using Qtkd.Api.Approvals;

namespace Qtkd.Api.Pricing;

public static class PricingModule
{
    public static IServiceCollection AddPricingModule(this IServiceCollection services)
    {
        services.AddScoped<CatalogOperations>();
        services.AddScoped<PriceListOperations>();
        services.AddScoped<IDocumentApprovalHandler, PriceListApprovalHandler>();
        services.AddScoped<IApprovalDocumentReader, PriceListApprovalDocumentReader>();
        services.AddHostedService<PriceListActivationJob>();
        return services;
    }
}
