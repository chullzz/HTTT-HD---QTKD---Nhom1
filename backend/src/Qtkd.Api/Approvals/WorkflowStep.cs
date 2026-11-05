namespace Qtkd.Api.Approvals;

/// <summary>
/// Một Bước duyệt trong Quy trình phê duyệt: chỉ định một Vai trò hoặc một Người dùng cụ thể
/// được xử lý ở bước đó (ADR 0006). Đúng một trong hai được đặt.
/// </summary>
public class WorkflowStep
{
    public Guid Id { get; set; }

    public Guid WorkflowDefinitionId { get; set; }

    public WorkflowDefinition WorkflowDefinition { get; set; } = null!;

    public int OrderNo { get; set; }

    public required string Name { get; set; }

    /// <summary>Mã Vai trò (<c>Role.Code</c>) được duyệt ở bước này; null nếu bước chỉ định đích danh Người dùng.</summary>
    public string? ApproverRoleCode { get; set; }

    /// <summary>Người dùng được chỉ định duyệt bước này; null nếu bước chỉ định theo Vai trò.</summary>
    public Guid? ApproverUserId { get; set; }
}
