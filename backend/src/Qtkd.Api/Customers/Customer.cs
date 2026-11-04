namespace Qtkd.Api.Customers;

public enum CustomerStatus
{
    /// <summary>Đang hoạt động: được chọn khi lập Hợp đồng.</summary>
    Active,

    /// <summary>Tạm ngưng: không được chọn khi lập Hợp đồng mới (xem CONTEXT.md).</summary>
    Suspended,
}

/// <summary>
/// Khách hàng: doanh nghiệp sử dụng dịch vụ của Công ty ABC, định danh duy nhất bằng mã số thuế.
/// BẢN TỐI THIỂU do TASK-07 tạo vì Hợp đồng cần tham chiếu tới Khách hàng; TASK-06 sẽ bổ sung các trường
/// còn lại (địa chỉ, người đại diện, liên hệ...) và màn hình tạo khách hàng.
/// </summary>
public class Customer
{
    public Guid Id { get; set; }

    /// <summary>Mã khách hàng do hệ thống sinh, dạng <c>KH-YYYY-NNNN</c>.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }

    public required string TaxCode { get; set; }

    public CustomerStatus Status { get; set; } = CustomerStatus.Active;
}
