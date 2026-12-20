using Microsoft.Extensions.DependencyInjection.Extensions;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Approvals;

/// <summary>
/// Đăng ký service của module Phê duyệt (ADR 0005). Loại hồ sơ tự đăng ký
/// <see cref="IDocumentApprovalHandler"/> của mình ở module tương ứng.
/// </summary>
public static class ApprovalsModule
{
    public static IServiceCollection AddApprovalsModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IApprovalService, ApprovalService>();
        services.AddScoped<IApprovalQueryService, ApprovalQueryService>();
        services.AddScoped<IWorkflowVersionService, WorkflowVersionService>();
        services.AddScoped<ApprovalPermissionImpact>();
        services.AddScoped<IDevBusinessSeeder, ApprovalDevSeed>();
        return services;
    }
}
