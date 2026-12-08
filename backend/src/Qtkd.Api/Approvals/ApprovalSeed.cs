namespace Qtkd.Api.Approvals;

/// <summary>
/// Dữ liệu mẫu cho Sprint 1: Quy trình phê duyệt Hợp đồng gồm hai Bước duyệt Pháp chế → Ban Giám đốc
/// (ADR 0005). Quy trình là dữ liệu, nên thêm Loại hồ sơ khác chỉ cần seed thêm, không sửa code engine.
/// Id cố định để migration và test luôn ra cùng một dữ liệu.
/// </summary>
public static class ApprovalSeed
{
    public const string PriceListDocumentType = "PriceList";
    public static readonly Guid PriceListDefinitionId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000002");
    public static readonly Guid PriceListDirectorStepId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000021");

    public const string ContractDocumentType = "Contract";

    public const string ContractDefinitionName = "Quy trình phê duyệt Hợp đồng";

    public static readonly Guid ContractDefinitionId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000001");

    public static readonly Guid PhapCheStepId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000011");

    public static readonly Guid BanGiamDocStepId = Guid.Parse("c0a7f3d1-5b2e-4e8a-9f61-000000000012");
}
