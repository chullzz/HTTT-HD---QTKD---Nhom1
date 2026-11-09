namespace Qtkd.Api.Identity;

/// <summary>Phòng ban: đơn vị tổ chức của công ty (xem CONTEXT.md).</summary>
public class Department
{
    public Guid Id { get; set; }

    /// <summary>Mã cố định, dùng trong code và cấu hình, ví dụ <c>PHAP_CHE</c>.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }

    public DateTimeOffset? CreatedAt { get; set; }
}
