using Qtkd.Api.Approvals;
using Qtkd.Api.Shared;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Qtkd.Api.Pricing;

public static class PricingModule
{
    public static IServiceCollection AddPricingModule(this IServiceCollection services)
    {
        // Đồ án sinh viên đủ điều kiện QuestPDF Community license.
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        services.AddScoped<CatalogOperations>();
        services.AddScoped<PriceListOperations>();
        services.AddScoped<IDevBusinessSeeder, CatalogDevSeed>();
        services.AddScoped<IDevBusinessSeeder, PriceListDevSeed>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IDocumentApprovalHandler, PriceListApprovalHandler>();
        services.AddScoped<IApprovalDocumentReader, PriceListApprovalDocumentReader>();
        services.AddHostedService<PriceListActivationJob>();
        return services;
    }
}
