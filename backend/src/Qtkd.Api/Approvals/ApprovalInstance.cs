namespace Qtkd.Api.Approvals;

/// <summary>
/// Một lần Hồ sơ đi qua Quy trình phê duyệt (CONTEXT.md). Tiến độ (bước hiện tại, người đang giữ,
/// bước đã xong/còn lại) nằm ở đây, không nằm trên Hồ sơ (ADR 0003).
/// Mỗi Hồ sơ chỉ có tối đa một Lượt duyệt đang chạy (ADR 0005).
/// </summary>
public class ApprovalInstance
{
    public Guid Id { get; set; }

    /// <summary>Mã Loại hồ sơ, khớp <see cref="WorkflowDefinition.DocumentType"/>.</summary>
    public required string DocumentType { get; set; }

    /// <summary>Id của Hồ sơ (hợp đồng, phụ lục, bảng giá...). Không đặt khóa ngoại vì Hồ sơ thuộc module khác.</summary>
    public Guid DocumentId { get; set; }

    public Guid WorkflowDefinitionId { get; set; }

    /// <summary>Số phiên bản của Quy trình phê duyệt được ghi nhận tại thời điểm Gửi duyệt (PB-12, PB-22).</summary>
    public int WorkflowVersionNumber { get; set; } = 1;

    public WorkflowDefinition WorkflowDefinition { get; set; } = null!;

    public ApprovalInstanceStatus Status { get; set; }

    /// <summary>Người gửi duyệt — cũng là Người phụ trách nhận lại Hồ sơ khi bị Yêu cầu sửa (ADR 0004).</summary>
    public Guid SubmittedByUserId { get; set; }

    public DateTimeOffset SubmittedAtUtc { get; set; }

    public DateTimeOffset? CompletedAtUtc { get; set; }

    public List<ApprovalInstanceStep> Steps { get; set; } = [];
}
