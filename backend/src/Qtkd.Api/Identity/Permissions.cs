using System.Text.Json;

namespace Qtkd.Api.Identity;

/// <summary>
/// Danh sách Quyền cố định trong hệ thống (PB-09, UC-09): phân hệ × thao tác.
/// Vai trò chọn từ danh sách này; quyền được lưu dạng JSON trong roles.permissions.
/// </summary>
public static class Permissions
{
    // Phân hệ Khách hàng (Customer)
    public const string CustomerView = "Customer.View";
    public const string CustomerCreate = "Customer.Create";
    public const string CustomerUpdate = "Customer.Update";
    public const string CustomerSuspend = "Customer.Suspend";

    // Phân hệ Hợp đồng (Contract)
    public const string ContractView = "Contract.View";
    public const string ContractList = "Contract.List";
    public const string ContractViewAll = "Contract.ViewAll";
    public const string ContractCreate = "Contract.Create";
    public const string ContractUpdate = "Contract.Update";
    public const string ContractSubmit = "Contract.Submit";
    public const string ContractCancel = "Contract.Cancel";

    // Phân hệ Phụ lục (ContractAmendment)
    public const string AmendmentView = "Amendment.View";
    public const string AmendmentCreate = "Amendment.Create";
    public const string AmendmentUpdate = "Amendment.Update";
    public const string AmendmentSubmit = "Amendment.Submit";

    // Phân hệ Bảng giá (PriceList)
    public const string PriceListView = "PriceList.View";
    public const string PriceListCreate = "PriceList.Create";
    public const string PriceListUpdate = "PriceList.Update";
    public const string PriceListSubmit = "PriceList.Submit";
    public const string PriceListApprove = "PriceList.Approve";

    // Phân hệ Sản lượng (Volume)
    public const string VolumeView = "Volume.View";
    public const string VolumeImport = "Volume.Import";
    public const string VolumeReconcile = "Volume.Reconcile";

    // Phân hệ Bảng thanh toán (Settlement)
    public const string SettlementView = "Settlement.View";
    public const string SettlementCreate = "Settlement.Create";
    public const string SettlementLock = "Settlement.Lock";
    public const string SettlementUnlock = "Settlement.Unlock";

    // Phân hệ Phê duyệt (Approval)
    public const string ApprovalView = "Approval.View";
    public const string ApprovalReview = "Approval.Review";
    public const string ApprovalApprove = "Approval.Approve";

    // Phân hệ Danh mục dịch vụ (ServiceCatalog)
    public const string ServiceCatalogView = "ServiceCatalog.View";
    public const string ServiceCatalogManage = "ServiceCatalog.Manage";

    // Phân hệ Quản trị hệ thống (System Administration)
    public const string UserView = "User.View";
    public const string UserManage = "User.Manage";
    public const string RoleView = "Role.View";
    public const string RoleManage = "Role.Manage";
    public const string AuditLogView = "AuditLog.View";
    public const string SystemManage = "System.Manage";

    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly<string>(
    [
        CustomerView, CustomerCreate, CustomerUpdate, CustomerSuspend,
        ContractView, ContractList, ContractViewAll, ContractCreate, ContractUpdate, ContractSubmit, ContractCancel,
        AmendmentView, AmendmentCreate, AmendmentUpdate, AmendmentSubmit,
        PriceListView, PriceListCreate, PriceListUpdate, PriceListSubmit, PriceListApprove,
        VolumeView, VolumeImport, VolumeReconcile,
        SettlementView, SettlementCreate, SettlementLock, SettlementUnlock,
        ApprovalView, ApprovalReview, ApprovalApprove,
        ServiceCatalogView, ServiceCatalogManage,
        UserView, UserManage, RoleView, RoleManage, AuditLogView, SystemManage
    ]);

    public static string[] Read(string? permissions)
    {
        if (string.IsNullOrEmpty(permissions))
        {
            return [];
        }

        try
        {
            return (JsonSerializer.Deserialize<string[]>(permissions) ?? [])
                .Where(code => All.Contains(code))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
