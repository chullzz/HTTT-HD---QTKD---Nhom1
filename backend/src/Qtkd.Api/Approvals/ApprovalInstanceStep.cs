namespace Qtkd.Api.Approvals;

/// <summary>
/// Một Bước duyệt trong Lượt duyệt. Danh sách Người duyệt được chốt khi Lượt duyệt vào bước
/// và không chứa người đã Gửi duyệt (ADR 0006).
/// </summary>
public class ApprovalInstanceStep
{
    public Guid Id { get; set; }

    public Guid ApprovalInstanceId { get; set; }

    public ApprovalInstance ApprovalInstance { get; set; } = null!;

    public Guid WorkflowStepId { get; set; }

    public WorkflowStep WorkflowStep { get; set; } = null!;

    public int OrderNo { get; set; }

    public ApprovalStepStatus Status { get; set; }

    public Guid? CompletedByUserId { get; set; }

    public DateTimeOffset? CompletedAtUtc { get; set; }

    public ApprovalAction? Action { get; set; }

    /// <summary>Lý do khi Yêu cầu sửa / Từ chối (bắt buộc, APR-03); ý kiến khi Đồng ý (không bắt buộc).</summary>
    public string? Reason { get; set; }

    /// <summary>Danh sách Người duyệt đã chốt khi Lượt duyệt vào bước này.</summary>
    public List<ApprovalStepApprover> Approvers { get; set; } = [];
}
