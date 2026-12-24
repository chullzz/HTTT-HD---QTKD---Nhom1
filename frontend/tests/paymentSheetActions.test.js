import test from 'node:test';
import assert from 'node:assert/strict';
import { getPaymentSheetActions } from '../src/services/paymentSheetActions.js';
import { PERMISSIONS } from '../src/services/permissions.js';

const owner = { id: 'u1', permissions: [PERMISSIONS.SettlementView, PERMISSIONS.SettlementCreate] };
const sheet = (status) => ({ createdBy: 'u1', status });

test('Submit is offered only when the customer agreed', () => {
  assert.deepEqual(getPaymentSheetActions(sheet('CustomerAgreed'), owner), { canSubmit: true, canSendForSigning: false });
  for (const status of ['Draft', 'CustomerDisputed', 'PendingApproval', 'RevisionRequested', 'Rejected']) {
    assert.deepEqual(getPaymentSheetActions(sheet(status), owner), { canSubmit: false, canSendForSigning: false });
  }
});

test('Send for signing is offered only when approved', () => {
  assert.deepEqual(getPaymentSheetActions(sheet('Approved'), owner), { canSubmit: false, canSendForSigning: true });
  assert.equal(getPaymentSheetActions(sheet('Signing'), owner).canSendForSigning, false);
});

test('Other users and users without permission get no action', () => {
  const none = { canSubmit: false, canSendForSigning: false };
  assert.deepEqual(getPaymentSheetActions(sheet('Approved'), { ...owner, id: 'u2' }), none);
  assert.deepEqual(getPaymentSheetActions(sheet('CustomerAgreed'), { ...owner, permissions: [PERMISSIONS.SettlementView] }), none);
  assert.deepEqual(getPaymentSheetActions(null, owner), none);
  assert.deepEqual(getPaymentSheetActions(sheet('Approved'), null), none);
});
