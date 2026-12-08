namespace Qtkd.Api.Approvals;

/// <summary>
/// Loại hồ sơ (DocumentType): phân loại Hồ sơ (hợp đồng, phụ lục, bảng giá, bảng thanh toán),
/// gắn với Quy trình phê duyệt theo <see cref="Code"/> (xem CONTEXT.md, UC-12).
/// </summary>
public class DocumentType
{
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string NumberPrefix { get; set; }
    public string[] RequiredFields { get; set; } = [];
    public string[] RequiredAttachments { get; set; } = [];
    public RejectionBehavior RejectionBehavior { get; set; } = RejectionBehavior.Terminate;
    public bool RequiresEsign { get; set; }
    public string? SignRounds { get; set; } // JSONB
    public string Status { get; set; } = "Active";
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
