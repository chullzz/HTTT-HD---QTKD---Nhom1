using Microsoft.Extensions.DependencyInjection.Extensions;
using Qtkd.Api.Approvals;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;

namespace Qtkd.Api.Billing;

public static class BillingModule
{
    public static IServiceCollection AddBillingModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<PaymentSheetOperations>();
        services.AddScoped<PaymentSheetAdjustments>();
        services.AddScoped<PaymentSheetSigningService>();
        services.AddScoped<PaymentSheetPublishingService>();
        services.AddScoped<ReceivableReconciliationsService>();
        services.AddScoped<ReceivableQueries>();
        services.AddScoped<ReceivablePaymentService>();
        services.AddScoped<IDocumentApprovalHandler, PaymentSheetApprovalHandler>();
        services.AddScoped<IApprovalDocumentReader, PaymentSheetApprovalDocumentReader>();
        services.AddScoped<PaymentSheetSigningDocumentHandler>();
        services.AddScoped<ISigningDocumentHandler>(sp => sp.GetRequiredService<PaymentSheetSigningDocumentHandler>());
        services.AddScoped<IDevBusinessSeeder, BillingDevSeed>();
        return services;
    }
}
