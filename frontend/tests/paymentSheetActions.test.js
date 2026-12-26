import test from 'node:test';
import assert from 'node:assert/strict';
import { getPaymentSheetActions } from '../src/services/paymentSheetActions.js';
import { PERMISSIONS } from '../src/services/permissions.js';

const owner = { id: 'u1', permissions: [PERMISSIONS.SettlementView, PERMISSIONS.SettlementCreate] };
const sheet = (status, extra = {}) => ({ createdBy: 'u1', status, isAdjustment: false, adjustments: [], ...extra });
const none = {
  canEditDirect: false,
  canExport: false,
  canSendReconciliation: false,
  canRecordReconciliation: false,
  canSubmit: false,
  canSendForSigning: false,
  canPublish: false,
  canCreateAdjustment: false,
};

test('Submit is offered only when the customer agreed', () => {
  assert.deepEqual(getPaymentSheetActions(sheet('CustomerAgreed'), owner), {
    ...none,
    canExport: true,
    canSubmit: true,
  });
  for (const status of ['Draft', 'CustomerDisputed', 'RevisionRequested']) {
    assert.deepEqual(getPaymentSheetActions(sheet(status), owner), {
      ...none,
      canEditDirect: true,
      canExport: true,
      canSendReconciliation: true,
    });
  }
  for (const status of ['PendingApproval', 'Rejected']) {
    assert.deepEqual(getPaymentSheetActions(sheet(status), owner), { ...none, canExport: true });
  }
});

test('Edit direct is blocked for adjustment sheets while reconciliation send remains available', () => {
  assert.deepEqual(getPaymentSheetActions(sheet('Draft', { isAdjustment: true }), owner), {
    ...none,
    canExport: true,
    canSendReconciliation: true,
  });
});

test('Record reconciliation is offered only when waiting customer', () => {
  assert.deepEqual(getPaymentSheetActions(sheet('WaitingCustomer'), owner), {
    ...none,
    canExport: true,
    canRecordReconciliation: true,
  });
});

test('Send for signing is offered only when approved', () => {
  assert.deepEqual(getPaymentSheetActions(sheet('Approved'), owner), {
    ...none,
    canExport: true,
    canSendForSigning: true,
    canCreateAdjustment: true,
  });
  assert.equal(getPaymentSheetActions(sheet('Signing'), owner).canSendForSigning, false);
});

test('Adjustment is offered on approved or fully signed originals only', () => {
  assert.equal(getPaymentSheetActions(sheet('SigningComplete'), owner).canCreateAdjustment, true);
  assert.equal(getPaymentSheetActions(sheet('SigningComplete'), { ...owner, id: 'u2' }).canCreateAdjustment, true);
  for (const status of ['Draft', 'PendingApproval', 'Signing', 'Published', 'Expired', 'Rejected']) {
    assert.equal(getPaymentSheetActions(sheet(status), owner).canCreateAdjustment, false);
  }
  assert.equal(getPaymentSheetActions(sheet('Approved', { isAdjustment: true }), owner).canCreateAdjustment, false);
});

test('An open adjustment blocks signing and another adjustment until it is rejected', () => {
  const withAdjustment = (status) => sheet('Approved', { adjustments: [{ status }] });
  assert.deepEqual(getPaymentSheetActions(withAdjustment('Draft'), owner), { ...none, canExport: true });
  assert.deepEqual(getPaymentSheetActions(withAdjustment('Rejected'), owner), {
    ...none,
    canExport: true,
    canSendForSigning: true,
    canCreateAdjustment: true,
  });
});

test('Publish is offered only to the owner of a fully signed sheet', () => {
  assert.equal(getPaymentSheetActions(sheet('SigningComplete'), owner).canPublish, true);
  assert.equal(getPaymentSheetActions(sheet('SigningComplete', { isAdjustment: true, adjustmentKind: 'Adjustment' }), owner).canPublish, true);
  for (const status of ['Draft', 'PendingApproval', 'Approved', 'Signing', 'Published', 'Expired', 'Rejected']) {
    assert.equal(getPaymentSheetActions(sheet(status), owner).canPublish, false);
  }
  assert.equal(getPaymentSheetActions(sheet('SigningComplete'), { ...owner, id: 'u2' }).canPublish, false);
  assert.equal(getPaymentSheetActions(sheet('SigningComplete'), { ...owner, permissions: [PERMISSIONS.SettlementView] }).canPublish, false);
});

test('Cancellation sheets and sheets with an open adjustment are not published', () => {
  assert.equal(getPaymentSheetActions(sheet('SigningComplete', { isAdjustment: true, adjustmentKind: 'Cancellation' }), owner).canPublish, false);
  assert.equal(getPaymentSheetActions(sheet('SigningComplete', { adjustments: [{ status: 'PendingApproval' }] }), owner).canPublish, false);
  assert.equal(getPaymentSheetActions(sheet('SigningComplete', { adjustments: [{ status: 'Rejected' }] }), owner).canPublish, true);
});

test('Other users and users without permission get no owner action', () => {
  assert.equal(getPaymentSheetActions(sheet('Approved'), { ...owner, id: 'u2' }).canSendForSigning, false);
  assert.deepEqual(getPaymentSheetActions(sheet('Approved'), { ...owner, permissions: [PERMISSIONS.SettlementView] }), none);
  assert.deepEqual(getPaymentSheetActions(sheet('CustomerAgreed'), { ...owner, permissions: [PERMISSIONS.SettlementView] }), none);
  assert.deepEqual(getPaymentSheetActions(null, owner), none);
  assert.deepEqual(getPaymentSheetActions(sheet('Approved'), null), none);
});
