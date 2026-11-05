namespace Qtkd.Api.Approvals;

/// <summary>
/// Một Người duyệt trong danh sách đã chốt của một Bước duyệt (ADR 0006). Danh sách này được chốt
/// lúc Lượt duyệt vào bước và không bao giờ chứa người đã Gửi duyệt.
/// </summary>
public class ApprovalStepApprover
{
    public Guid Id { get; set; }

    public Guid ApprovalInstanceStepId { get; set; }

    public ApprovalInstanceStep ApprovalInstanceStep { get; set; } = null!;

    public Guid UserId { get; set; }
}
