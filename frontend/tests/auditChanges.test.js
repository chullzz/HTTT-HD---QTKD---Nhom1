import test from 'node:test';
import assert from 'node:assert/strict';
import { parseChanges } from '../src/services/auditChanges.js';

test('parseChanges expands { before, after } audit payloads into field-level rows', () => {
  const json = JSON.stringify({
    before: {
      expiryDate: '2019-12-31T00:00:00+00:00',
      paymentTerms: 'Thanh toán trong 30 ngày',
    },
    after: {
      expiryDate: '2020-06-30T00:00:00+00:00',
      paymentTerms: 'Thanh toán trong 60 ngày',
      note: 'Gia hạn lần 1',
    },
  });

  assert.deepEqual(parseChanges(json), [
    {
      field: 'expiryDate',
      oldValue: '2019-12-31T00:00:00+00:00',
      newValue: '2020-06-30T00:00:00+00:00',
    },
    {
      field: 'paymentTerms',
      oldValue: 'Thanh toán trong 30 ngày',
      newValue: 'Thanh toán trong 60 ngày',
    },
    {
      field: 'note',
      oldValue: '—',
      newValue: 'Gia hạn lần 1',
    },
  ]);
});

test('parseChanges still supports { field: { old, new } } and flat objects', () => {
  const result = parseChanges({
    status: { old: 'Draft', new: 'PendingApproval' },
    version: 2,
  });

  assert.deepEqual(result, [
    { field: 'status', oldValue: 'Draft', newValue: 'PendingApproval' },
    { field: 'version', oldValue: '—', newValue: '2' },
  ]);
});

test('parseChanges returns null for empty, invalid JSON, or non-object values', () => {
  assert.equal(parseChanges(null), null);
  assert.equal(parseChanges(''), null);
  assert.equal(parseChanges('{invalid'), null);
  assert.equal(parseChanges('["a"]'), null);
});
