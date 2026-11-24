namespace Qtkd.Api.Identity;

/// <summary>
/// Vai trò: gói quyền đầy đủ gán cho Người dùng (xem CONTEXT.md).
/// Danh sách mã Quyền của Vai trò được lưu trong cột JSONB permissions.
/// </summary>
public class Role
{
    public Guid Id { get; set; }

    /// <summary>Mã cố định, ví dụ <c>NV_PHAP_CHE</c>. Bước duyệt sẽ tham chiếu vai trò qua mã này.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }

    public string? Description { get; set; }

    public string[]? Permissions { get; set; }

    public DateTimeOffset? CreatedAt { get; set; }
}
