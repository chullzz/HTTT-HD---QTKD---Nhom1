import test from 'node:test';
import assert from 'node:assert/strict';
import {
  MAX_ACKNOWLEDGE_NOTE_LENGTH,
  PRODUCTION_WARNING_STATUSES,
  PRODUCTION_WARNING_STATUS_META,
  PRODUCTION_WARNING_TYPES,
  PRODUCTION_WARNING_TYPE_META,
  canAcknowledgeProductionWarning,
  canRunProductionValidation,
  countWarningsByType,
  filterProductionWarnings,
  formatDeviationPercent,
  groupWarningsByVolumeId,
  validateAcknowledgeNote,
} from '../src/services/productionValidation.js';

test('warning types and statuses cover all four UC-35 rules with clean Vietnamese labels', () => {
  assert.deepEqual(Object.keys(PRODUCTION_WARNING_TYPE_META).sort(), [
    PRODUCTION_WARNING_TYPES.AbnormalQuantity,
    PRODUCTION_WARNING_TYPES.DuplicateDocumentNumber,
    PRODUCTION_WARNING_TYPES.OutOfContractTerm,
    PRODUCTION_WARNING_TYPES.ServiceOutOfScope,
  ]);

  for (const meta of Object.values(PRODUCTION_WARNING_TYPE_META)) {
    assert.ok(meta.label);
    assert.ok(meta.shortLabel);
    assert.doesNotMatch(meta.label, /\b(UC|PB|PAY|CTR|PRC|APR)-\d+/);
  }

  assert.deepEqual(Object.keys(PRODUCTION_WARNING_STATUS_META).sort(), [
    PRODUCTION_WARNING_STATUSES.Acknowledged,
    PRODUCTION_WARNING_STATUSES.Open,
  ]);
});

test('canRunProductionValidation and canAcknowledgeProductionWarning enforce permissions and period lock', () => {
  assert.equal(canRunProductionValidation({}), false);
  assert.equal(canRunProductionValidation({ canImport: true }), true);
  assert.equal(canRunProductionValidation({ canReconcile: true }), true);
  assert.equal(canRunProductionValidation({ isLocked: true, canImport: true, canReconcile: true }), false);

  const sampleWarning = { id: 'w-1', status: 'Open' };
  assert.equal(canAcknowledgeProductionWarning(null, { canImport: true }), false);
  assert.equal(canAcknowledgeProductionWarning(sampleWarning, { isLocked: false, canImport: false, canReconcile: false }), false);
  assert.equal(canAcknowledgeProductionWarning(sampleWarning, { isLocked: true, canImport: true, canReconcile: true }), false);
  assert.equal(canAcknowledgeProductionWarning(sampleWarning, { isLocked: false, canImport: true }), true);
  assert.equal(canAcknowledgeProductionWarning(sampleWarning, { isLocked: false, canReconcile: true }), true);
});

test('validateAcknowledgeNote requires non-empty note within length limit', () => {
  const emptyErr = validateAcknowledgeNote('   ');
  assert.ok(emptyErr);
  assert.doesNotMatch(emptyErr, /\b(UC|PB)-\d+/);

  const longErr = validateAcknowledgeNote('a'.repeat(MAX_ACKNOWLEDGE_NOTE_LENGTH + 1));
  assert.ok(longErr);

  assert.equal(validateAcknowledgeNote('Đã đối chiếu biên bản giao nhận thực tế tại cảng.'), null);
});

test('filterProductionWarnings and countWarningsByType filter and aggregate accurately', () => {
  const warnings = [
    { id: '1', warningType: 'DuplicateDocumentNumber', status: 'Open' },
    { id: '2', warningType: 'DuplicateDocumentNumber', status: 'Acknowledged' },
    { id: '3', warningType: 'AbnormalQuantity', status: 'Open' },
    { id: '4', warningType: 'ServiceOutOfScope', status: 'Open' },
  ];

  assert.deepEqual(countWarningsByType(warnings), {
    DuplicateDocumentNumber: 2,
    OutOfContractTerm: 0,
    ServiceOutOfScope: 1,
    AbnormalQuantity: 1,
  });

  assert.equal(filterProductionWarnings(warnings, {}).length, 4);
  assert.equal(filterProductionWarnings(warnings, { warningType: 'DuplicateDocumentNumber' }).length, 2);
  assert.equal(filterProductionWarnings(warnings, { status: 'Open' }).length, 3);
  assert.deepEqual(
    filterProductionWarnings(warnings, { warningType: 'DuplicateDocumentNumber', status: 'Acknowledged' }).map((w) => w.id),
    ['2']
  );
});

test('groupWarningsByVolumeId maps warnings to both primary volumeId and relatedVolumeIds without duplicates', () => {
  const w1 = { id: 'w-1', volumeId: 'vol-a', relatedVolumeIds: ['vol-a', 'vol-b'] };
  const w2 = { id: 'w-2', volumeId: 'vol-b', relatedVolumeIds: ['vol-b'] };

  const grouped = groupWarningsByVolumeId([w1, w2]);
  assert.deepEqual(grouped.get('vol-a').map((w) => w.id), ['w-1']);
  assert.deepEqual(grouped.get('vol-b').map((w) => w.id), ['w-1', 'w-2']);
  assert.equal(grouped.has('vol-c'), false);
});

test('formatDeviationPercent formats signed Vietnamese percentages cleanly', () => {
  assert.equal(formatDeviationPercent(null), '');
  assert.equal(formatDeviationPercent(''), '');
  assert.equal(formatDeviationPercent(75), '+75%');
  assert.equal(formatDeviationPercent(-62.5), '-62,5%');
});
