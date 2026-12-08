using Qtkd.Api.Approvals;

namespace Qtkd.Api.Pricing;

/// <summary>Loại hồ sơ có sẵn. Id cố định để migration và test luôn ra cùng dữ liệu.</summary>
public static class DocumentTypeSeed
{
    public static readonly DocumentType PriceList = new()
    {
        Id = Guid.Parse("d0c7e000-5b2e-4e8a-9f61-000000000002"),
        Code = ApprovalSeed.PriceListDocumentType,
        Name = "Bảng giá",
        NumberPrefix = "BG",
        RequiresEsign = false,
        Status = "Active",
        CreatedAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero),
    };

    public static readonly DocumentType Contract = new()
    {
        Id = Guid.Parse("d0c7e000-5b2e-4e8a-9f61-000000000001"),
        Code = ApprovalSeed.ContractDocumentType,
        Name = "Hợp đồng",
        NumberPrefix = "HD",
        RequiresEsign = false,
        Status = "Active",
        CreatedAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero),
    };

    public static readonly DocumentType Addendum = new()
    {
        Id = Guid.Parse("d0c7e000-5b2e-4e8a-9f61-000000000003"),
        Code = ApprovalSeed.AddendumDocumentType,
        Name = "Phụ lục hợp đồng",
        NumberPrefix = "PL",
        RequiresEsign = false,
        Status = "Active",
        CreatedAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero),
    };
}
