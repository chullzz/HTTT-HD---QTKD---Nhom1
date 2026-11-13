using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;

namespace Qtkd.Api.Contracts;

/// <summary>Đăng ký service của module Hợp đồng. Bảng khai báo trong <see cref="ContractConfiguration"/>.</summary>
public static class ContractsModule
{
    public static IServiceCollection AddContractsModule(this IServiceCollection services)
    {
        services.AddScoped<ContractApprovalHandler>();
        services.AddScoped<IDocumentApprovalHandler, ContractApprovalHandler>();
        services.AddScoped<IApprovalDocumentReader, ContractApprovalDocumentReader>();
        return services;
    }
}
