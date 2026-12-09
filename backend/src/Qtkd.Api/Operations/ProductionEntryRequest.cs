namespace Qtkd.Api.Operations;

/// <summary>
/// Lần ghi nhận sản lượng đã xử lý, khóa theo (người dùng, <c>Idempotency-Key</c>) để chống double submit
/// (đề bài mục 5.5). Gửi lại cùng khóa và cùng nội dung thì trả đúng kết quả đã lưu, không ghi thêm.
/// </summary>
public class ProductionEntryRequest
{
    public Guid Id { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid IdempotencyKey { get; set; }

    /// <summary>Manual (nhập tay) hoặc Import (xác nhận lưu từ Excel).</summary>
    public required string Kind { get; set; }

    public required string RequestHash { get; set; }

    /// <summary>Phản hồi JSON đã trả cho lần ghi nhận thành công.</summary>
    public required string ResultJson { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
