// Danh mục Quyền cố định và quy tắc phân quyền giao diện (PB-09, UC-09, TASK-27).
// Mã quyền khớp 1-1 với backend/src/Qtkd.Api/Identity/Permissions.cs.

export const PERMISSIONS = Object.freeze({
  CustomerView: 'Customer.View',
  CustomerCreate: 'Customer.Create',
  CustomerUpdate: 'Customer.Update',
  CustomerSuspend: 'Customer.Suspend',

  ContractView: 'Contract.View',
  ContractList: 'Contract.List',
  ContractViewAll: 'Contract.ViewAll',
  ContractCreate: 'Contract.Create',
  ContractUpdate: 'Contract.Update',
  ContractSubmit: 'Contract.Submit',
  ContractCancel: 'Contract.Cancel',

  AmendmentView: 'Amendment.View',
  AmendmentCreate: 'Amendment.Create',
  AmendmentUpdate: 'Amendment.Update',
  AmendmentSubmit: 'Amendment.Submit',

  PriceListView: 'PriceList.View',
  PriceListCreate: 'PriceList.Create',
  PriceListUpdate: 'PriceList.Update',
  PriceListSubmit: 'PriceList.Submit',
  PriceListApprove: 'PriceList.Approve',

  VolumeView: 'Volume.View',
  VolumeImport: 'Volume.Import',
  VolumeReconcile: 'Volume.Reconcile',
  VolumeLock: 'Volume.Lock',
  VolumeAdjustLocked: 'Volume.AdjustLocked',

  SettlementView: 'Settlement.View',
  SettlementCreate: 'Settlement.Create',
  SettlementLock: 'Settlement.Lock',
  SettlementUnlock: 'Settlement.Unlock',

  ApprovalView: 'Approval.View',
  ApprovalReview: 'Approval.Review',
  ApprovalApprove: 'Approval.Approve',

  ServiceCatalogView: 'ServiceCatalog.View',
  ServiceCatalogManage: 'ServiceCatalog.Manage',

  UserView: 'User.View',
  UserManage: 'User.Manage',
  RoleView: 'Role.View',
  RoleManage: 'Role.Manage',
  AuditLogView: 'AuditLog.View',
  SystemManage: 'System.Manage',
});

export const PERMISSION_MODULES = [
  {
    key: 'Customer',
    label: 'Khách hàng',
    actions: [
      { code: PERMISSIONS.CustomerView, label: 'Xem' },
      { code: PERMISSIONS.CustomerCreate, label: 'Tạo' },
      { code: PERMISSIONS.CustomerUpdate, label: 'Sửa' },
      { code: PERMISSIONS.CustomerSuspend, label: 'Tạm ngưng / Kích hoạt' },
    ],
  },
  {
    key: 'Contract',
    label: 'Hợp đồng',
    actions: [
      { code: PERMISSIONS.ContractView, label: 'Xem chi tiết' },
      { code: PERMISSIONS.ContractList, label: 'Xem danh sách' },
      { code: PERMISSIONS.ContractViewAll, label: 'Xem toàn bộ' },
      { code: PERMISSIONS.ContractCreate, label: 'Tạo' },
      { code: PERMISSIONS.ContractUpdate, label: 'Sửa' },
      { code: PERMISSIONS.ContractSubmit, label: 'Gửi duyệt' },
      { code: PERMISSIONS.ContractCancel, label: 'Hủy' },
    ],
  },
  {
    key: 'Amendment',
    label: 'Phụ lục hợp đồng',
    actions: [
      { code: PERMISSIONS.AmendmentView, label: 'Xem' },
      { code: PERMISSIONS.AmendmentCreate, label: 'Tạo' },
      { code: PERMISSIONS.AmendmentUpdate, label: 'Sửa' },
      { code: PERMISSIONS.AmendmentSubmit, label: 'Gửi duyệt' },
    ],
  },
  {
    key: 'PriceList',
    label: 'Bảng giá',
    actions: [
      { code: PERMISSIONS.PriceListView, label: 'Xem' },
      { code: PERMISSIONS.PriceListCreate, label: 'Tạo' },
      { code: PERMISSIONS.PriceListUpdate, label: 'Sửa' },
      { code: PERMISSIONS.PriceListSubmit, label: 'Gửi duyệt' },
      { code: PERMISSIONS.PriceListApprove, label: 'Phê duyệt' },
    ],
  },
  {
    key: 'Volume',
    label: 'Sản lượng',
    actions: [
      { code: PERMISSIONS.VolumeView, label: 'Xem' },
      { code: PERMISSIONS.VolumeImport, label: 'Nhập' },
      { code: PERMISSIONS.VolumeReconcile, label: 'Đối soát' },
      { code: PERMISSIONS.VolumeLock, label: 'Khóa kỳ' },
      { code: PERMISSIONS.VolumeAdjustLocked, label: 'Sửa sau khóa kỳ' },
    ],
  },
  {
    key: 'Settlement',
    label: 'Bảng thanh toán',
    actions: [
      { code: PERMISSIONS.SettlementView, label: 'Xem' },
      { code: PERMISSIONS.SettlementCreate, label: 'Tạo' },
      { code: PERMISSIONS.SettlementLock, label: 'Khóa kỳ' },
      { code: PERMISSIONS.SettlementUnlock, label: 'Sửa sau khóa kỳ' },
    ],
  },
  {
    key: 'Approval',
    label: 'Phê duyệt',
    actions: [
      { code: PERMISSIONS.ApprovalView, label: 'Xem chờ duyệt' },
      { code: PERMISSIONS.ApprovalReview, label: 'Thẩm định / Xử lý' },
      { code: PERMISSIONS.ApprovalApprove, label: 'Phê duyệt cuối' },
    ],
  },
  {
    key: 'ServiceCatalog',
    label: 'Danh mục dịch vụ',
    actions: [
      { code: PERMISSIONS.ServiceCatalogView, label: 'Xem' },
      { code: PERMISSIONS.ServiceCatalogManage, label: 'Quản lý' },
    ],
  },
  {
    key: 'System',
    label: 'Quản trị hệ thống',
    actions: [
      { code: PERMISSIONS.UserView, label: 'Xem người dùng' },
      { code: PERMISSIONS.UserManage, label: 'Quản lý người dùng' },
      { code: PERMISSIONS.RoleView, label: 'Xem vai trò' },
      { code: PERMISSIONS.RoleManage, label: 'Quản lý vai trò' },
      { code: PERMISSIONS.AuditLogView, label: 'Xem nhật ký' },
      { code: PERMISSIONS.SystemManage, label: 'Cấu hình hệ thống' },
    ],
  },
];

// 6 Phòng ban chuẩn theo CONTEXT.md và IdentitySeed.cs.
export const DEPARTMENT_GROUPS = [
  { code: 'KINH_DOANH', name: 'Kinh doanh', roleCodes: ['NV_KINH_DOANH', 'TP_KINH_DOANH'] },
  { code: 'KHAI_THAC', name: 'Khai thác', roleCodes: ['NV_KHAI_THAC', 'TP_KHAI_THAC'] },
  { code: 'KE_TOAN', name: 'Kế toán', roleCodes: ['NV_KE_TOAN', 'TP_KE_TOAN'] },
  { code: 'PHAP_CHE', name: 'Pháp chế', roleCodes: ['NV_PHAP_CHE', 'TP_PHAP_CHE'] },
  { code: 'BAN_GIAM_DOC', name: 'Ban Giám đốc', roleCodes: ['GIAM_DOC'] },
  { code: 'QUAN_TRI', name: 'Quản trị hệ thống', roleCodes: ['QUAN_TRI'] },
];

function extractPermissionList(userOrPermissions) {
  if (Array.isArray(userOrPermissions)) return userOrPermissions;
  if (Array.isArray(userOrPermissions?.permissions)) return userOrPermissions.permissions;
  return [];
}

export function hasPermission(userOrPermissions, code) {
  if (!code) return true;
  return extractPermissionList(userOrPermissions).includes(code);
}

export function hasRequiredPermissions(userOrPermissions, requiredPermissions) {
  if (!requiredPermissions || requiredPermissions.length === 0) return true;
  const required = Array.isArray(requiredPermissions) ? requiredPermissions : [requiredPermissions];
  const granted = extractPermissionList(userOrPermissions);
  return required.every((code) => granted.includes(code));
}

export function hasAnyPermission(userOrPermissions, anyPermissions) {
  if (!anyPermissions || anyPermissions.length === 0) return true;
  const candidates = Array.isArray(anyPermissions) ? anyPermissions : [anyPermissions];
  const granted = extractPermissionList(userOrPermissions);
  return candidates.some((code) => granted.includes(code));
}

export function canAccessRoute(userOrPermissions, route) {
  if (!route) return false;
  return (
    hasRequiredPermissions(userOrPermissions, route.requiredPermissions)
    && hasAnyPermission(userOrPermissions, route.anyRequiredPermissions)
  );
}

export function getVisibleRoutes(allRoutes, userOrPermissions) {
  return allRoutes.filter((route) => !route.hidden && canAccessRoute(userOrPermissions, route));
}

export function getDefaultPathForUser(allRoutes, userOrPermissions) {
  const firstVisible = getVisibleRoutes(allRoutes, userOrPermissions)[0];
  if (firstVisible) return firstVisible.path;
  const firstAllowed = allRoutes.find(
    (route) => !route.path.includes(':') && canAccessRoute(userOrPermissions, route),
  );
  return firstAllowed?.path ?? allRoutes.find((route) => !route.hidden && !route.path.includes(':'))?.path ?? '/login';
}

export function buildPermissionMatrix(availableCodes) {
  const allowed = availableCodes?.length ? new Set(availableCodes) : null;
  const known = new Set();
  const rows = PERMISSION_MODULES
    .map((group) => {
      const actions = group.actions.filter((action) => !allowed || allowed.has(action.code));
      actions.forEach((action) => known.add(action.code));
      return { ...group, actions };
    })
    .filter((group) => group.actions.length > 0);

  if (allowed) {
    const extra = [...allowed].filter((code) => !known.has(code));
    if (extra.length > 0) {
      rows.push({
        key: 'Other',
        label: 'Quyền khác',
        actions: extra.map((code) => ({ code, label: code })),
      });
    }
  }
  return rows;
}

export function groupRolesByDepartment(roles) {
  const byCode = new Map(roles.map((role) => [role.code, role]));
  const assigned = new Set();
  const groups = DEPARTMENT_GROUPS.map((dept) => {
    const deptRoles = dept.roleCodes
      .map((code) => byCode.get(code))
      .filter(Boolean);
    deptRoles.forEach((role) => assigned.add(role.id));
    return { ...dept, roles: deptRoles };
  });

  const customRoles = roles.filter((role) => !assigned.has(role.id));
  if (customRoles.length > 0) {
    groups.push({ code: 'CUSTOM', name: 'Vai trò tạo mới', roleCodes: [], roles: customRoles });
  }
  return groups;
}
