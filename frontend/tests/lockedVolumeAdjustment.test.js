import test from 'node:test';
import assert from 'node:assert/strict';
import {
  buildAdjustmentRequest,
  canAdjustLockedVolume,
  describeAffectedSheet,
  toFieldErrors,
} from '../src/services/lockedVolumeAdjustment.js';
import { PERMISSIONS } from '../src/services/permissions.js';

const manager = { permissions: [PERMISSIONS.VolumeView, PERMISSIONS.VolumeAdjustLocked] };
const staff = { permissions: [PERMISSIONS.VolumeView, PERMISSIONS.VolumeImport, PERMISSIONS.VolumeReconcile] };

test('only users with the special permission see the action, and only on locked periods', () => {
  assert.equal(canAdjustLockedVolume(manager, true), true);
  assert.equal(canAdjustLockedVolume(manager, false), false);
  assert.equal(canAdjustLockedVolume(staff, true), false);
  assert.equal(canAdjustLockedVolume(null, true), false);
});

test('a reason and a valid new quantity are required', () => {
  const build = (patch) => buildAdjustmentRequest({ quantity: '12', reason: 'Sai phiếu', currentQuantity: 15, ...patch });
  assert.ok(build({ reason: '   ' }).errors.reason);
  assert.ok(build({ reason: 'x'.repeat(501) }).errors.reason);
  for (const quantity of ['', '-1', 'abc', '1,23456', '1.000', '15', '15,0']) {
    const result = build({ quantity });
    assert.ok(result.errors.newQuantity, quantity);
    assert.equal(result.body, null);
  }
});

test('a valid form sends the value the user was looking at', () => {
  const { errors, body } = buildAdjustmentRequest({ quantity: '12,5', reason: ' Sai phiếu ', currentQuantity: 15, acknowledged: true });
  assert.deepEqual(errors, {});
  assert.deepEqual(body, { newQuantity: 12.5, reason: 'Sai phiếu', expectedQuantity: 15, acknowledgePaymentSheets: true });
  assert.equal(buildAdjustmentRequest({ quantity: '0', reason: 'Hủy chuyến', currentQuantity: 15 }).body.newQuantity, 0);
});

test('affected payment sheets show a readable status and next step', () => {
  assert.deepEqual(describeAffectedSheet({ status: 'Approved', requiredAction: 'CreateAdjustment' }), {
    status: 'Đã duyệt',
    action: 'Không sửa trực tiếp bảng này. Kế toán cần lập hồ sơ điều chỉnh.',
  });
  assert.equal(describeAffectedSheet({ status: 'CustomerAgreed', requiredAction: 'Recalculate' }).status, 'Khách hàng đã đồng ý');
  assert.match(describeAffectedSheet({ status: 'Draft', requiredAction: 'Recalculate' }).action, /tính lại/);
  assert.match(describeAffectedSheet({ status: 'Signing', requiredAction: 'CancelSigning' }).action, /hủy phiên ký/);
  assert.match(describeAffectedSheet({ status: 'Approved', requiredAction: 'ResolveOpenAdjustment' }).action, /xử lý hồ sơ đó trước/);
  assert.match(describeAffectedSheet({ status: 'SigningComplete', requiredAction: 'ReviewAdjustmentSheet' }).action, /chưa hỗ trợ điều chỉnh tiếp/);
});

test('API validation errors map to form fields', () => {
  assert.deepEqual(toFieldErrors({ payload: { errors: { reason: ['Thiếu lý do'], other: ['x'] } } }), { reason: 'Thiếu lý do' });
  assert.deepEqual(toFieldErrors(new Error('network')), {});
});
