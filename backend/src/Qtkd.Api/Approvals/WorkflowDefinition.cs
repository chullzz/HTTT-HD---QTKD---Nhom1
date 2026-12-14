namespace Qtkd.Api.Approvals;

/// <summary>
/// Quy trình phê duyệt của một Loại hồ sơ (CONTEXT.md). Quy trình và các Bước duyệt là dữ liệu,
/// không viết cứng theo Loại hồ sơ (ADR 0005).
/// </summary>
public class WorkflowDefinition
{
    public Guid Id { get; set; }

    public required string Name { get; set; }

    /// <summary>Mô tả quy trình, tùy chọn (UC-13 bước 4).</summary>
    public string? Description { get; set; }

    /// <summary>Mã Loại hồ sơ, ví dụ <c>Contract</c>. Mỗi Loại hồ sơ cắm vào module qua interface riêng (ADR 0005).</summary>
    public required string DocumentType { get; set; }

    /// <summary>Số thứ tự phiên bản quy trình của cùng một Loại hồ sơ, tăng dần từ 1 (UC-20, PB-22).</summary>
    public int VersionNumber { get; set; } = 1;

    /// <summary>Trạng thái phiên bản quy trình (UC-20).</summary>
    public WorkflowDefinitionStatus Status { get; set; } = WorkflowDefinitionStatus.Active;

    /// <summary>Phiên bản chống sửa đè khi cấu hình hoặc kích hoạt quy trình (UC-14, UC-20).</summary>
    public int Version { get; set; } = 1;

    public List<WorkflowStep> Steps { get; set; } = [];
}
