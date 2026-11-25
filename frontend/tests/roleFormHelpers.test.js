import test from 'node:test';
import assert from 'node:assert/strict';
import {
  hasBlockingApprovalImpact,
  normalizeServerErrors,
  toRoleDraft,
  toggleCodeInList,
  toggleGroupInList,
  validateRoleFields,
} from '../src/services/roleFormHelpers.js';

test('validateRoleFields validates create and edit role inputs', () => {
  const createErrors = validateRoleFields(
    { code: 'invalid-code!', name: '  ', permissionCodes: [] },
    { requireCode: true },
  );
  assert.ok(createErrors.code);
  assert.ok(createErrors.name);
  assert.ok(createErrors.permissionCodes);

  const validCreate = validateRoleFields(
    { code: 'KIEM_SOAT', name: 'Kiểm soát nội bộ', permissionCodes: ['Role.View'] },
    { requireCode: true },
  );
  assert.deepEqual(validCreate, {});

  const editErrors = validateRoleFields({ name: 'Pháp chế', permissionCodes: [] });
  assert.equal(editErrors.code, undefined);
  assert.equal(editErrors.name, undefined);
  assert.ok(editErrors.permissionCodes);
});

test('toggleCodeInList and toggleGroupInList toggle single and grouped permissions', () => {
  const added = toggleCodeInList(['Role.View'], 'Role.Manage');
  assert.deepEqual(added, ['Role.View', 'Role.Manage']);

  const removed = toggleCodeInList(added, 'Role.View');
  assert.deepEqual(removed, ['Role.Manage']);

  const groupSelected = toggleGroupInList(['Role.Manage'], ['Role.View', 'Role.Manage', 'AuditLog.View']);
  assert.deepEqual(groupSelected.sort(), ['AuditLog.View', 'Role.Manage', 'Role.View']);

  const groupCleared = toggleGroupInList(groupSelected, ['Role.View', 'Role.Manage', 'AuditLog.View']);
  assert.deepEqual(groupCleared, []);
});

test('hasBlockingApprovalImpact distinguishes blocking vs confirmable 409 conflicts (UC-09 A3.1)', () => {
  assert.equal(hasBlockingApprovalImpact([]), false);
  assert.equal(
    hasBlockingApprovalImpact([
      { approvalInstanceId: '1', hasOtherApprover: true },
      { approvalInstanceId: '2', hasOtherApprover: true },
    ]),
    false,
  );
  assert.equal(
    hasBlockingApprovalImpact([
      { approvalInstanceId: '1', hasOtherApprover: true },
      { approvalInstanceId: '2', hasOtherApprover: false },
    ]),
    true,
  );
});

test('toRoleDraft and normalizeServerErrors handle nullables and PascalCase keys', () => {
  assert.deepEqual(toRoleDraft({ name: 'Kế toán', description: null, permissionCodes: ['Payment.View'] }), {
    name: 'Kế toán',
    description: '',
    permissionCodes: ['Payment.View'],
  });

  assert.deepEqual(
    normalizeServerErrors({ Code: ['Mã vai trò đã tồn tại.'], PermissionCodes: ['Phải chọn ít nhất một quyền.'] }),
    { code: 'Mã vai trò đã tồn tại.', permissionCodes: 'Phải chọn ít nhất một quyền.' },
  );
});
