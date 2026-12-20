import test from 'node:test';
import assert from 'node:assert/strict';
import {
  buildPeriodQuery,
  describePeriodProblem,
  groupErrorsByRow,
  nextIdempotencyKey,
  parseQuantityInput,
  toConfirmRows,
  validateImportFile,
  validatePeriodInput,
  RECONCILIATION_STATUS_LABELS,
} from '../src/services/productionVolume.js';

test('buildPeriodQuery encodes the three period parameters', () => {
  assert.equal(
    buildPeriodQuery('abc', '2027-03-01', '2027-03-31'),
    'contractId=abc&periodStart=2027-03-01&periodEnd=2027-03-31',
  );
});

test('validatePeriodInput requires contract and both dates, in order', () => {
  assert.deepEqual(Object.keys(validatePeriodInput({})), ['contractId', 'periodStart', 'periodEnd']);
  assert.deepEqual(validatePeriodInput({ contractId: 'c', periodStart: '2027-03-01', periodEnd: '2027-03-31' }), {});
  assert.ok(validatePeriodInput({ contractId: 'c', periodStart: '2027-04-01', periodEnd: '2027-03-31' }).periodStart);
});

test('validateImportFile accepts only non-empty .xlsx within the size limit', () => {
  assert.equal(validateImportFile({ name: 'a.xlsx', size: 10 }), null);
  assert.equal(validateImportFile({ name: 'A.XLSX', size: 10 }), null);
  assert.ok(validateImportFile(null));
  assert.ok(validateImportFile({ name: 'a.csv', size: 10 }));
  assert.ok(validateImportFile({ name: 'a.xlsx', size: 0 }));
  assert.ok(validateImportFile({ name: 'a.xlsx', size: 11 * 1024 * 1024 }));
});

test('describePeriodProblem maps contract and locked-period errors, ignores others', () => {
  const contract = describePeriodProblem({ payload: { reason: 'ContractNotActiveInPeriod', detail: 'Hết hạn.' }, message: 'x' });
  assert.equal(contract.message, 'Hết hạn.');
  const locked = describePeriodProblem({ payload: { reason: 'PeriodLocked', detail: 'Đã khóa.' }, message: 'x' });
  assert.match(locked.message, /Trưởng phòng Khai thác/);
  assert.doesNotMatch(locked.message, /UC-/);
  const overlap = describePeriodProblem({ payload: { reason: 'PeriodOverlap', detail: 'Chồng lấn kỳ 03/2027.' }, message: 'x' });
  assert.equal(overlap.message, 'Chồng lấn kỳ 03/2027.');
  assert.equal(describePeriodProblem({ payload: { reason: 'Other' } }), null);
  assert.equal(describePeriodProblem(null), null);
});

test('groupErrorsByRow sorts rows and labels columns', () => {
  const grouped = groupErrorsByRow([
    { rowNumber: 5, field: 'quantity', message: 'q' },
    { rowNumber: 3, field: 'serviceCode', message: 's' },
    { rowNumber: 5, field: 'documentNumber', message: 'd' },
  ]);
  assert.deepEqual(grouped.map((g) => g.rowNumber), [3, 5]);
  assert.deepEqual(grouped[1].errors.map((e) => e.label), ['Số lượng', 'Số chứng từ']);
});

test('toConfirmRows keeps only the fields the API needs', () => {
  const rows = toConfirmRows([{
    rowNumber: 2, serviceCode: 'DV1', serviceName: 'x', unit: 'u', occurrenceDate: '2027-03-01',
    quantity: 3, documentNumber: 'CT', documentDate: undefined,
  }]);
  assert.deepEqual(rows, [{
    rowNumber: 2, serviceCode: 'DV1', occurrenceDate: '2027-03-01', quantity: 3, documentNumber: 'CT', documentDate: null,
  }]);
});

test('nextIdempotencyKey keeps the key for the same content and renews it when content changes', () => {
  let n = 0;
  const generate = () => `key-${++n}`;
  const first = nextIdempotencyKey(null, 'a', generate);
  assert.equal(nextIdempotencyKey(first, 'a', generate).key, first.key);
  assert.notEqual(nextIdempotencyKey(first, 'b', generate).key, first.key);
});

test('every reconciliation status has a Vietnamese label', () => {
  assert.deepEqual(Object.keys(RECONCILIATION_STATUS_LABELS).sort(), [
    'Agreed', 'Disputed', 'PendingCustomerReconciliation', 'PendingReReconciliation', 'PendingReconciliation',
  ]);
});

test('parseQuantityInput never reads a thousands separator as a decimal point', () => {
  assert.ok(parseQuantityInput('1.000').error);
  assert.ok(parseQuantityInput(' 12.500.000 ').error);
  assert.deepEqual(parseQuantityInput('1.000,5'), { value: '1000.5' });
  assert.deepEqual(parseQuantityInput('12,125'), { value: '12.125' });
  assert.deepEqual(parseQuantityInput('1.5'), { value: '1.5' });
  assert.deepEqual(parseQuantityInput('0.125'), { value: '0.125' });
  assert.deepEqual(parseQuantityInput('1000'), { value: '1000' });
});

test('the agreed status uses the glossary name', () => {
  assert.equal(RECONCILIATION_STATUS_LABELS.Agreed, 'Đã đồng ý');
});
