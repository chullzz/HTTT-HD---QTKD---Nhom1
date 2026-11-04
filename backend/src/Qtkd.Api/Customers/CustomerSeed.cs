namespace Qtkd.Api.Customers;

/// <summary>Dữ liệu mẫu khách hàng cho demo Sprint 1. Id cố định để migration và test luôn ra cùng dữ liệu.</summary>
public static class CustomerSeed
{
    public static readonly Customer HaiAn = new()
    {
        Id = Guid.Parse("c1a0b2d3-4e5f-4a6b-8c7d-000000000001"),
        Code = "KH-2026-0148",
        Name = "Công ty TNHH Logistics Hải An",
        TaxCode = "0314582796",
        Status = CustomerStatus.Active,
    };

    public static readonly Customer DongPhuong = new()
    {
        Id = Guid.Parse("c1a0b2d3-4e5f-4a6b-8c7d-000000000002"),
        Code = "KH-2026-0102",
        Name = "Công ty CP Xuất nhập khẩu Đông Phương",
        TaxCode = "0201985432",
        Status = CustomerStatus.Active,
    };

    /// <summary>Khách hàng đang Tạm ngưng: dùng để kiểm tra không chọn được khi lập Hợp đồng.</summary>
    public static readonly Customer BienViet = new()
    {
        Id = Guid.Parse("c1a0b2d3-4e5f-4a6b-8c7d-000000000003"),
        Code = "KH-2026-0126",
        Name = "Công ty TNHH Thương mại Biển Việt",
        TaxCode = "0312876540",
        Status = CustomerStatus.Suspended,
    };

    public static readonly Customer[] All = [HaiAn, DongPhuong, BienViet];
}
