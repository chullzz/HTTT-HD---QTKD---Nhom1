using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Qtkd.Api.Approvals;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;

namespace Qtkd.Api.Contracts;

/// <summary>Đăng ký service của module Hợp đồng. Bảng khai báo trong <see cref="ContractConfiguration"/>.</summary>
public static class ContractsModule
{
    public static IServiceCollection AddContractsModule(this IServiceCollection services)
    {
        services.AddScoped<ContractApprovalHandler>();
        services.AddScoped<IDocumentApprovalHandler, ContractApprovalHandler>();
        services.AddScoped<IApprovalDocumentReader, ContractApprovalDocumentReader>();
        services.AddScoped<IDocumentApprovalHandler, AddendumApprovalHandler>();
        services.AddScoped<IApprovalDocumentReader, AddendumApprovalDocumentReader>();
        services.AddScoped<ISigningDocumentHandler, ContractSigningDocumentHandler>();
        services.AddScoped<ISigningDocumentHandler, AddendumSigningDocumentHandler>();
        services.AddScoped<ContractLifecycle>();
        services.AddScoped<IDevBusinessSeeder, ContractDevSeed>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddHostedService<ContractLifecycleJob>();
        return services;
    }
}
