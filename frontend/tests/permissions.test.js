import test from 'node:test';
import assert from 'node:assert/strict';
import {
  DEPARTMENT_GROUPS,
  PERMISSIONS,
  buildPermissionMatrix,
  canAccessRoute,
  getDefaultPathForUser,
  getVisibleRoutes,
  groupRolesByDepartment,
  hasPermission,
  hasRequiredPermissions,
} from '../src/services/permissions.js';

const SAMPLE_ROUTES = [
  { path: '/khach-hang', hidden: false, requiredPermissions: [PERMISSIONS.CustomerView] },
  { path: '/hop-dong', hidden: false, requiredPermissions: [PERMISSIONS.ContractView, PERMISSIONS.ContractList] },
  { path: '/hop-dong/tao-moi', hidden: true, requiredPermissions: [PERMISSIONS.ContractCreate] },
  { path: '/hop-dong/:contractId', hidden: true, requiredPermissions: [PERMISSIONS.ContractView] },
  { path: '/ho-so-cho-duyet', hidden: false, requiredPermissions: [PERMISSIONS.ApprovalView] },
  {
    path: '/ho-so-cho-duyet/:instanceId',
    hidden: true,
    anyRequiredPermissions: [PERMISSIONS.ApprovalView, PERMISSIONS.ContractView, PERMISSIONS.PriceListView],
  },
  { path: '/vai-tro-phan-quyen', hidden: false, requiredPermissions: [PERMISSIONS.RoleView] },
];

test('hasPermission and hasRequiredPermissions enforce all required codes', () => {
  const salesUser = { permissions: [PERMISSIONS.CustomerView, PERMISSIONS.ContractView] };
  assert.equal(hasPermission(salesUser, PERMISSIONS.CustomerView), true);
  assert.equal(hasPermission(salesUser, PERMISSIONS.RoleManage), false);
  assert.equal(hasRequiredPermissions(salesUser, [PERMISSIONS.ContractView, PERMISSIONS.ContractList]), false);
  assert.equal(hasRequiredPermissions(salesUser, [PERMISSIONS.CustomerView]), true);
  assert.equal(hasRequiredPermissions(null, [PERMISSIONS.CustomerView]), false);
});

test('getVisibleRoutes hides unauthorized and hidden routes', () => {
  const legalUser = { permissions: [PERMISSIONS.ApprovalView, PERMISSIONS.ContractView] };
  const visible = getVisibleRoutes(SAMPLE_ROUTES, legalUser);
  assert.deepEqual(visible.map((r) => r.path), ['/ho-so-cho-duyet']);
});

test('getDefaultPathForUser selects first allowed route and never returns parameterized paths', () => {
  const adminUser = { permissions: [PERMISSIONS.RoleView, PERMISSIONS.RoleManage] };
  assert.equal(getDefaultPathForUser(SAMPLE_ROUTES, adminUser), '/vai-tro-phan-quyen');

  const salesUser = { permissions: [PERMISSIONS.CustomerView] };
  assert.equal(getDefaultPathForUser(SAMPLE_ROUTES, salesUser), '/khach-hang');

  // NV_KHAI_THAC chỉ có Contract.View (không có Contract.List) -> không được điều hướng tới '/hop-dong/:contractId'.
  const opsUser = { permissions: [PERMISSIONS.ContractView] };
  const opsDefault = getDefaultPathForUser(SAMPLE_ROUTES, opsUser);
  assert.equal(opsDefault.includes(':'), false);
});

test('canAccessRoute supports anyRequiredPermissions for shared approval detail route', () => {
  const approvalDetailRoute = SAMPLE_ROUTES.find((r) => r.path === '/ho-so-cho-duyet/:instanceId');
  assert.equal(canAccessRoute({ permissions: [PERMISSIONS.PriceListView] }, approvalDetailRoute), true);
  assert.equal(canAccessRoute({ permissions: [PERMISSIONS.ApprovalView] }, approvalDetailRoute), true);
  assert.equal(canAccessRoute({ permissions: [PERMISSIONS.ServiceCatalogView] }, approvalDetailRoute), false);
});

test('groupRolesByDepartment covers all 6 departments and separates custom roles', () => {
  assert.equal(DEPARTMENT_GROUPS.length, 6);
  const roles = [
    { id: '1', code: 'NV_KINH_DOANH', name: 'Nhân viên Kinh doanh' },
    { id: '2', code: 'QUAN_TRI', name: 'Quản trị hệ thống' },
    { id: '3', code: 'CUSTOM_AUDIT', name: 'Kiểm soát viên' },
  ];
  const groups = groupRolesByDepartment(roles);
  assert.equal(groups.length, 7);
  assert.equal(groups.find((g) => g.code === 'KINH_DOANH').roles.length, 1);
  assert.equal(groups.find((g) => g.code === 'QUAN_TRI').roles.length, 1);
  assert.equal(groups.find((g) => g.code === 'CUSTOM').roles[0].code, 'CUSTOM_AUDIT');
});

test('buildPermissionMatrix filters by backend permission catalog and includes extra codes', () => {
  const matrix = buildPermissionMatrix([PERMISSIONS.RoleView, PERMISSIONS.RoleManage, 'Custom.Extra']);
  assert.equal(matrix.length, 2);
  assert.equal(matrix[0].key, 'System');
  assert.deepEqual(matrix[0].actions.map((a) => a.code), [PERMISSIONS.RoleView, PERMISSIONS.RoleManage]);
  assert.equal(matrix[1].key, 'Other');
  assert.equal(matrix[1].actions[0].code, 'Custom.Extra');
});
