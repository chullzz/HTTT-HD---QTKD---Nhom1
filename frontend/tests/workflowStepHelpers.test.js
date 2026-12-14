import test from 'node:test';
import assert from 'node:assert/strict';
import {
  approverLabel,
  moveStepIds,
  toStepDraft,
  toStepPayload,
  validateStepDraft,
} from '../src/services/workflowStepHelpers.js';

test('moveStepIds swaps with the neighbour and refuses to move past the ends', () => {
  assert.deepEqual(moveStepIds(['a', 'b', 'c'], 2, -1), ['a', 'c', 'b']);
  assert.deepEqual(moveStepIds(['a', 'b', 'c'], 0, 1), ['b', 'a', 'c']);
  assert.equal(moveStepIds(['a', 'b', 'c'], 0, -1), null);
  assert.equal(moveStepIds(['a', 'b', 'c'], 2, 1), null);
});

test('approverLabel shows role or user names from the options', () => {
  const options = {
    roles: [{ code: 'GIAM_DOC', name: 'Giám đốc', approverCount: 1 }],
    users: [{ id: 'u1', fullName: 'Phạm Đức Hùng', roleName: 'Giám đốc', canApprove: true }],
  };
  assert.equal(approverLabel({ approverRoleCode: 'GIAM_DOC' }, options), 'Vai trò: Giám đốc');
  assert.equal(approverLabel({ approverUserId: 'u1' }, options), 'Người dùng: Phạm Đức Hùng');
  assert.equal(approverLabel({ approverRoleCode: 'KHAC' }, options), 'Vai trò: KHAC');
  assert.equal(approverLabel({ approverUserId: 'u9' }, null), 'Người dùng: không còn trong hệ thống');
});

test('validateStepDraft requires a name and the chosen kind of approver', () => {
  assert.deepEqual(validateStepDraft({ name: 'Pháp chế', kind: 'role', roleCode: 'PHAP_CHE', userId: '' }), {});
  assert.deepEqual(validateStepDraft({ name: 'BGĐ', kind: 'user', roleCode: '', userId: 'u1' }), {});

  const empty = validateStepDraft({ name: '  ', kind: 'role', roleCode: '', userId: 'u1' });
  assert.ok(empty.name);
  assert.ok(empty.approver);
  assert.ok(validateStepDraft({ name: 'x'.repeat(201), kind: 'user', userId: 'u1' }).name);
  assert.ok(validateStepDraft({ name: 'BGĐ', kind: 'user', roleCode: 'GIAM_DOC', userId: '' }).approver);
});

test('toStepPayload sends exactly one approver and round-trips through toStepDraft', () => {
  const byRole = toStepPayload({ name: ' Pháp chế ', kind: 'role', roleCode: 'PHAP_CHE', userId: 'u1' }, 3);
  assert.deepEqual(byRole, { name: 'Pháp chế', approverRoleCode: 'PHAP_CHE', approverUserId: null, version: 3 });

  const draft = toStepDraft({ id: 's1', name: 'BGĐ', approverRoleCode: null, approverUserId: 'u1' });
  assert.deepEqual(draft, { id: 's1', name: 'BGĐ', kind: 'user', roleCode: '', userId: 'u1' });
  assert.deepEqual(toStepPayload(draft, 4), { name: 'BGĐ', approverRoleCode: null, approverUserId: 'u1', version: 4 });
  assert.deepEqual(toStepDraft(null), { name: '', kind: 'role', roleCode: '', userId: '' });
});
