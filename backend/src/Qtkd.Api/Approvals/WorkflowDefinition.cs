namespace Qtkd.Api.Approvals;

/// <summary>
/// Quy trình phê duyệt của một Loại hồ sơ (CONTEXT.md). Quy trình và các Bước duyệt là dữ liệu,
/// không viết cứng theo Loại hồ sơ (ADR 0005).
/// </summary>
public class WorkflowDefinition
{
    public Guid Id { get; set; }

    public required string Name { get; set; }

    /// <summary>Mã Loại hồ sơ, ví dụ <c>Contract</c>. Mỗi Loại hồ sơ cắm vào module qua interface riêng (ADR 0005).</summary>
    public required string DocumentType { get; set; }

    public bool IsActive { get; set; }

    public List<WorkflowStep> Steps { get; set; } = [];
}
