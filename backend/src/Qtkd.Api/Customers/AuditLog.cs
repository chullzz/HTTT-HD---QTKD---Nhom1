using Qtkd.Api.Identity;

namespace Qtkd.Api.Customers;

/// <summary>Nhật ký tạo Khách hàng; lưu cùng giao dịch với Khách hàng.</summary>
public class AuditLog
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public DateTimeOffset OccurredAt { get; set; }
    public string Action { get; set; } = "CreateCustomer";
    public string Result { get; set; } = "Succeeded";
}
