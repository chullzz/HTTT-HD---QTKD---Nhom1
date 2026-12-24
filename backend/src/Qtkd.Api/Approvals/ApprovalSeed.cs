namespace Qtkd.Api.Approvals;

/// <summary>
/// Dữ liệu mẫu quy trình phê duyệt theo từng Loại hồ sơ (ADR 0005, ADR 0014):
/// Hợp đồng và Phụ lục hợp đồng gồm hai Bước duyệt Pháp chế → Ban Giám đốc; Bảng giá và Bảng thanh toán gồm một Bước duyệt Ban Giám đốc.
/// Quy trình là dữ liệu, nên thêm Loại hồ sơ khác chỉ cần seed thêm, không sửa code engine.
/// Id cố định để migration và test luôn ra cùng một dữ liệu.
/// </summary>
public static class ApprovalSeed
{
    public const string PriceListDocumentType = "PriceList";
    public static readonly Guid PriceListDefinitionId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000002");
    public static readonly Guid PriceListDirectorStepId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000021");

    public const string PaymentSheetDocumentType = "PaymentSheet";
    public const string PaymentSheetDefinitionName = "Quy trình phê duyệt Bảng thanh toán";
    public static readonly Guid PaymentSheetDefinitionId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000004");
    public static readonly Guid PaymentSheetDirectorStepId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000041");

    public const string ContractDocumentType = "Contract";

    public const string ContractDefinitionName = "Quy trình phê duyệt Hợp đồng";

    public static readonly Guid ContractDefinitionId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000001");

    public static readonly Guid PhapCheStepId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000011");

    public static readonly Guid BanGiamDocStepId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000012");

    public const string AddendumDocumentType = "Addendum";

    public const string AddendumDefinitionName = "Quy trình phê duyệt Phụ lục hợp đồng";

    public static readonly Guid AddendumDefinitionId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000003");

    public static readonly Guid AddendumPhapCheStepId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000031");

    public static readonly Guid AddendumBanGiamDocStepId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000032");
}
