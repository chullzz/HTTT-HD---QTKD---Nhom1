import test from 'node:test';
import assert from 'node:assert/strict';
import {
  buildProductionPeriodQuery,
  buildPaymentSheetQuery,
  getProductionConfirmationBanner,
  getPaymentSheetAdjustmentMeta,
  getPaymentSheetStatusSummary,
  formatCurrencyAmount,
  formatQuantity,
  formatTaxRatePercent,
  formatUtcDate,
} from '../src/services/customerPortalBilling.js';

test('buildProductionPeriodQuery omits empty filters and keeps valid ones', () => {
  assert.equal(buildProductionPeriodQuery({}), '');
  assert.equal(
    buildProductionPeriodQuery({
      contractId: 'c-1',
      periodId: '',
      serviceId: 's-2',
      reconciliationStatus: 'Agreed',
    }),
    'contractId=c-1&serviceId=s-2&reconciliationStatus=Agreed'
  );
});

test('buildPaymentSheetQuery omits empty filters and keeps valid ones', () => {
  assert.equal(buildPaymentSheetQuery({}), '');
  assert.equal(
    buildPaymentSheetQuery({ contractId: 'c-1', periodId: 'p-1', status: 'Approved' }),
    'contractId=c-1&periodId=p-1&status=Approved'
  );
});

test('getProductionConfirmationBanner distinguishes confirmed, pending, and updating states', () => {
  const pending = getProductionConfirmationBanner({
    reconciliationStatus: 'PendingCustomerReconciliation',
    isLocked: false,
  });
  assert.equal(pending.tone, 'warning');
  assert.equal(pending.showConfirmShortcut, true);
  assert.doesNotMatch(pending.description, /UC-\d+|PAY-\d+|PB-\d+/i);

  const lockedAgreed = getProductionConfirmationBanner({
    reconciliationStatus: 'Agreed',
    isLocked: true,
  });
  assert.equal(lockedAgreed.tone, 'success');
  assert.equal(lockedAgreed.showConfirmShortcut, false);
  assert.match(lockedAgreed.label, /Đã xác nhận/);
  assert.match(lockedAgreed.label, /Đã khóa/);

  const unlockedAgreed = getProductionConfirmationBanner({
    reconciliationStatus: 'Agreed',
    isLocked: false,
  });
  assert.equal(unlockedAgreed.tone, 'success');
  assert.match(unlockedAgreed.label, /Chưa khóa/);

  const legacyReconciled = getProductionConfirmationBanner({
    reconciliationStatus: 'Reconciled',
    isLocked: true,
  });
  assert.equal(legacyReconciled.tone, 'success');
  assert.equal(legacyReconciled.showConfirmShortcut, false);
  assert.match(legacyReconciled.label, /Đã xác nhận/);
  assert.match(legacyReconciled.label, /Đã khóa/);

  const disputed = getProductionConfirmationBanner({
    reconciliationStatus: 'Disputed',
    isLocked: false,
  });
  assert.equal(disputed.tone, 'error');
  assert.equal(disputed.showConfirmShortcut, false);

  const updating = getProductionConfirmationBanner({
    reconciliationStatus: 'PendingReconciliation',
    isLocked: false,
  });
  assert.equal(updating.tone, 'info');
  assert.equal(updating.showConfirmShortcut, false);
});

test('getPaymentSheetStatusSummary maps all three axes and non-effective states', () => {
  const effectiveApproved = getPaymentSheetStatusSummary({
    status: 'Approved',
    reconciliationStatus: 'Agreed',
    approvalStatus: 'Approved',
    esignStatus: 'Signing',
    isEffective: true,
  });
  assert.equal(effectiveApproved.isEffective, true);
  assert.equal(effectiveApproved.reconciliation.badge, 'active');
  assert.equal(effectiveApproved.approval.badge, 'active');
  assert.equal(effectiveApproved.esign.badge, 'warning');
  assert.doesNotMatch(effectiveApproved.reconciliation.label, /PAY-\d+|UC-\d+/i);

  const expired = getPaymentSheetStatusSummary({
    status: 'Expired',
    reconciliationStatus: null,
    approvalStatus: 'Expired',
    esignStatus: 'Signed',
    isEffective: false,
  });
  assert.equal(expired.isEffective, false);
  assert.equal(expired.approval.label, 'Hết hiệu lực');
  assert.equal(expired.esign.badge, 'active');

  const disputed = getPaymentSheetStatusSummary({
    status: 'CustomerDisputed',
    reconciliationStatus: 'Disputed',
    approvalStatus: 'NotSubmitted',
    esignStatus: null,
    isEffective: false,
  });
  assert.equal(disputed.isEffective, false);
  assert.equal(disputed.reconciliation.badge, 'error');
  assert.equal(disputed.esign.label, 'Chưa gửi ký');

  const pendingCustomer = getPaymentSheetStatusSummary({
    status: 'WaitingCustomer',
    reconciliationStatus: 'PendingCustomerReconciliation',
    approvalStatus: 'NotSubmitted',
    esignStatus: null,
    isEffective: true,
  });
  assert.equal(pendingCustomer.reconciliation.badge, 'warning');
  assert.equal(pendingCustomer.reconciliation.label, 'Chờ khách hàng đối soát');
});

test('date, currency, quantity, and tax rate formatters produce readable Vietnamese output', () => {
  assert.equal(formatUtcDate('2026-12-05T00:00:00Z'), '05/12/2026');
  assert.equal(formatUtcDate(null), '—');
  assert.match(formatCurrencyAmount(1250000), /1[.,]250[.,]000/);
  assert.equal(formatCurrencyAmount(0), '0');
  assert.equal(formatCurrencyAmount(null), '—');
  assert.equal(formatCurrencyAmount(''), '—');
  assert.match(formatQuantity(12.5), /12[.,]5/);
  assert.equal(formatQuantity(0), '0');
  assert.equal(formatQuantity(null), '—');
  assert.equal(formatQuantity(undefined), '—');
  assert.equal(formatTaxRatePercent(0.08), '8%');
  assert.equal(formatTaxRatePercent(0.1), '10%');
  assert.equal(formatTaxRatePercent(0), '0%');
  assert.equal(formatTaxRatePercent(null), '—');
});

test('getPaymentSheetAdjustmentMeta distinguishes regular, adjustment, and cancellation sheets', () => {
  assert.equal(getPaymentSheetAdjustmentMeta(null), null);
  assert.equal(getPaymentSheetAdjustmentMeta({ isAdjustment: false }), null);

  const adjustment = getPaymentSheetAdjustmentMeta({
    isAdjustment: true,
    adjustmentKind: 'Adjustment',
  });
  assert.equal(adjustment.kind, 'Adjustment');
  assert.equal(adjustment.shortLabel, 'Điều chỉnh');
  assert.equal(adjustment.fullLabel, 'Hồ sơ điều chỉnh');
  assert.equal(adjustment.badge, 'warning');
  assert.match(adjustment.originalPrefix, /Điều chỉnh/);
  assert.match(adjustment.linkLabelPrefix, /Hồ sơ điều chỉnh/);
  assert.doesNotMatch(adjustment.replacedOriginalMessage, /UC-\d+|PAY-\d+|PB-\d+/i);

  const legacyAdjustment = getPaymentSheetAdjustmentMeta({
    isAdjustment: true,
    adjustmentKind: null,
  });
  assert.equal(legacyAdjustment.kind, 'Adjustment');
  assert.equal(legacyAdjustment.shortLabel, 'Điều chỉnh');

  const cancellation = getPaymentSheetAdjustmentMeta({
    isAdjustment: true,
    adjustmentKind: 'Cancellation',
  });
  assert.equal(cancellation.kind, 'Cancellation');
  assert.equal(cancellation.shortLabel, 'Bảng hủy');
  assert.equal(cancellation.fullLabel, 'Bảng hủy bảng thanh toán');
  assert.equal(cancellation.badge, 'error');
  assert.match(cancellation.originalPrefix, /Hủy/);
  assert.match(cancellation.linkLabelPrefix, /Bảng hủy/);
  assert.match(cancellation.emptyLinesMessage, /Bảng hủy/);
  assert.doesNotMatch(cancellation.replacedOriginalMessage, /UC-\d+|PAY-\d+|PB-\d+/i);
});
