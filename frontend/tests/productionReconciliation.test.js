import test from 'node:test';
import assert from 'node:assert/strict';
import {
  RECONCILIATION_ACTION_LABELS,
  RECONCILIATION_STATUS_BADGES,
  buildPeriodsFilterQuery,
  buildStatementFileName,
  canExportStatement,
  canRecordManualReconciliation,
  canSendReconciliation,
  evaluateLockEligibility,
  resolveInitialSendDueDateIso,
  validateManualReconciliation,
} from '../src/services/productionReconciliation.js';

test('buildPeriodsFilterQuery builds query parameters for customer, contract, status, lock filter and keyword', () => {
  assert.equal(buildPeriodsFilterQuery({}), '');
  assert.equal(
    buildPeriodsFilterQuery({
      customerId: 'cust-1',
      contractId: 'ctr-2',
      reconciliationStatus: 'Agreed',
      lockFilter: 'UNLOCKED',
      q: '  03/2027  ',
    }),
    'customerId=cust-1&contractId=ctr-2&reconciliationStatus=Agreed&isLocked=false&q=03%2F2027',
  );
  assert.equal(
    buildPeriodsFilterQuery({ lockFilter: 'LOCKED' }),
    'isLocked=true',
  );
});

test('canExportStatement requires at least one volume row in the period', () => {
  assert.equal(canExportStatement(null), false);
  assert.equal(canExportStatement({ totalVolumeRows: 0 }), false);
  assert.equal(canExportStatement({ totalVolumeRows: 3, isLocked: false }), true);
  assert.equal(canExportStatement({ totalVolumeRows: 3, isLocked: true }), true);
});

test('canSendReconciliation and canRecordManualReconciliation block locked periods unless re-reconciling', () => {
  assert.equal(canSendReconciliation({ totalVolumeRows: 0, isLocked: false }), false);
  assert.equal(canSendReconciliation({ totalVolumeRows: 2, isLocked: false, reconciliationStatus: 'PendingReconciliation' }), true);
  assert.equal(canSendReconciliation({ totalVolumeRows: 2, isLocked: true, reconciliationStatus: 'Agreed' }), false);
  assert.equal(canSendReconciliation({ totalVolumeRows: 2, isLocked: true, reconciliationStatus: 'PendingReReconciliation' }), true);

  assert.equal(canRecordManualReconciliation({ totalVolumeRows: 0, isLocked: false }), false);
  assert.equal(canRecordManualReconciliation({ totalVolumeRows: 2, isLocked: false, reconciliationStatus: 'Disputed' }), true);
  assert.equal(canRecordManualReconciliation({ totalVolumeRows: 2, isLocked: true, reconciliationStatus: 'Agreed' }), false);
  assert.equal(canRecordManualReconciliation({ totalVolumeRows: 2, isLocked: true, reconciliationStatus: 'PendingCustomerReconciliation' }), true);
});

test('evaluateLockEligibility allows locking only when unlocked, non-empty and Agreed, without leaking internal rule codes', () => {
  assert.equal(evaluateLockEligibility(null).canLock, false);
  assert.equal(evaluateLockEligibility({ isLocked: true, totalVolumeRows: 3, reconciliationStatus: 'Agreed' }).canLock, false);
  assert.equal(evaluateLockEligibility({ isLocked: false, totalVolumeRows: 0, reconciliationStatus: 'Agreed' }).canLock, false);

  for (const status of ['PendingReconciliation', 'PendingCustomerReconciliation', 'Disputed', 'PendingReReconciliation']) {
    const res = evaluateLockEligibility({ isLocked: false, totalVolumeRows: 4, reconciliationStatus: status });
    assert.equal(res.canLock, false);
    assert.ok(res.reason);
    assert.doesNotMatch(res.reason, /\b(UC|PB|PAY|CTR|PRC|APR)-\d+/);
  }

  const eligible = evaluateLockEligibility({ isLocked: false, totalVolumeRows: 4, reconciliationStatus: 'Agreed' });
  assert.deepEqual(eligible, { canLock: true, reason: null });
});

test('validateManualReconciliation requires reason when Disputed and validates evidence files', () => {
  assert.ok(validateManualReconciliation({ decision: '' }).decision);
  assert.deepEqual(validateManualReconciliation({ decision: 'Agreed', note: '' }), {});
  assert.ok(validateManualReconciliation({ decision: 'Disputed', note: '   ' }).note);
  assert.deepEqual(
    validateManualReconciliation({
      decision: 'Disputed',
      note: 'Khách hàng phản hồi lệch 2 container.',
      files: [{ name: 'bien-ban.pdf', size: 1024 }],
    }),
    {},
  );
  assert.ok(
    validateManualReconciliation({
      decision: 'Agreed',
      note: 'OK',
      files: [{ name: 'script.exe', size: 1024 }],
    }).files,
  );
  assert.ok(
    validateManualReconciliation({
      decision: 'Agreed',
      note: 'OK',
      files: [{ name: 'empty.pdf', size: 0 }],
    }).files,
  );
  assert.ok(
    validateManualReconciliation({
      decision: 'Agreed',
      note: 'OK',
      files: [{ name: 'oversize.pdf', size: 11 * 1024 * 1024 }],
    }).files,
  );
});

test('buildStatementFileName formats deterministic Vietnamese filename with version or preview tag', () => {
  assert.equal(
    buildStatementFileName({
      contractCode: 'HD-2027/01',
      periodStart: '2027-03-01',
      periodEnd: '2027-03-31',
      statementVersion: 0,
    }, '.pdf'),
    'BangKeSanLuong_HD-202701_20270301_20270331_XemTruoc.pdf',
  );
  assert.equal(
    buildStatementFileName({
      contractCode: 'HD-2027-01',
      periodStart: '2027-03-01',
      periodEnd: '2027-03-31',
      statementVersion: 2,
    }, '.xlsx'),
    'BangKeSanLuong_HD-2027-01_20270301_20270331_v2.xlsx',
  );
});

test('status badges and action labels cover all reconciliation states and actions', () => {
  assert.deepEqual(Object.keys(RECONCILIATION_STATUS_BADGES).sort(), [
    'Agreed',
    'Disputed',
    'PendingCustomerReconciliation',
    'PendingReReconciliation',
    'PendingReconciliation',
  ]);
  assert.ok(RECONCILIATION_ACTION_LABELS.PeriodLocked);
  assert.ok(RECONCILIATION_ACTION_LABELS.ManualCustomerAgreed);
  assert.ok(RECONCILIATION_ACTION_LABELS.ManualCustomerDisputed);
});

test('resolveInitialSendDueDateIso prefills only future due dates and clears past or invalid dates', () => {
  const now = new Date('2027-04-10T10:00:00Z');
  assert.equal(resolveInitialSendDueDateIso('', now), '');
  assert.equal(resolveInitialSendDueDateIso(null, now), '');
  assert.equal(resolveInitialSendDueDateIso('invalid', now), '');
  assert.equal(resolveInitialSendDueDateIso('2027-04-09T23:59:59+07:00', now), '');
  assert.equal(resolveInitialSendDueDateIso('2027-04-10T10:00:00Z', now), '');
  assert.equal(resolveInitialSendDueDateIso('2027-04-15T23:59:59+07:00', now), '2027-04-15');
});
