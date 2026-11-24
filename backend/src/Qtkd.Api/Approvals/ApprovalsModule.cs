namespace Qtkd.Api.Approvals;

/// <summary>
/// Đăng ký service của module Phê duyệt (ADR 0005). Loại hồ sơ tự đăng ký
/// <see cref="IDocumentApprovalHandler"/> của mình ở module tương ứng.
/// </summary>
public static class ApprovalsModule
{
    public static IServiceCollection AddApprovalsModule(this IServiceCollection services)
    {
        services.AddScoped<IApprovalService, ApprovalService>();
        services.AddScoped<IApprovalQueryService, ApprovalQueryService>();
        services.AddScoped<ApprovalPermissionImpact>();
        return services;
    }
}
