using Qtkd.Api.Customers;
using Qtkd.Api.Identity;

namespace Qtkd.Api.Contracts;

/// <summary>Trạng thái Hợp đồng (ADR 0003). Hợp đồng mới luôn ở <see cref="Draft"/>.</summary>
public enum ContractStatus
{
    Draft,
    PendingApproval,
    RevisionRequested,
    Rejected,
    Approved,
    Active,
    Expired,
    Cancelled,
}

/// <summary>Hợp đồng: thỏa thuận cung cấp dịch vụ giữa Công ty ABC và một Khách hàng (xem CONTEXT.md).</summary>
public class Contract
{
    public Guid Id { get; set; }

    /// <summary>Mã hợp đồng do hệ thống sinh, dạng <c>HD-YYYY-NNNN</c>; người dùng không nhập tay.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }

    public Guid CustomerId { get; set; }

    public Customer Customer { get; set; } = null!;

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    public decimal Value { get; set; }

    /// <summary>Mã tiền tệ, hiện hỗ trợ <c>VND</c> và <c>USD</c>.</summary>
    public required string Currency { get; set; }

    public required string PaymentTerms { get; set; }

    public required string ServiceTerms { get; set; }

    public ContractStatus Status { get; set; } = ContractStatus.Draft;

    /// <summary>Người phụ trách: nhân viên Kinh doanh đã tạo hợp đồng (xem CONTEXT.md).</summary>
    public Guid OwnerId { get; set; }

    public User Owner { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
}
