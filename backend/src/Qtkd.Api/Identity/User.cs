namespace Qtkd.Api.Identity;

/// <summary>Người dùng: nhân viên nội bộ, thuộc đúng một Phòng ban và có đúng một Vai trò (xem CONTEXT.md).</summary>
public class User
{
    public Guid Id { get; set; }

    public required string FullName { get; set; }

    public required string Email { get; set; }

    public Guid DepartmentId { get; set; }

    public Department Department { get; set; } = null!;

    public Guid RoleId { get; set; }

    public Role Role { get; set; } = null!;
}
