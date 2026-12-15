import test from 'node:test';
import assert from 'node:assert/strict';
import { validateAddendumDraft } from '../src/services/contractDraft.js';

const validAddendum = () => ({
  code: 'HD-2026-0001-PL01',
  isAddendum: true,
  parentContract: { id: 'p1', code: 'HD-2026-0001' },
  customer: { id: 'c1', name: 'Công ty A', status: 'Active' },
  changeTypes: ['Term', 'PaymentTerms'],
  serviceTerms: 'Gia hạn và đổi hạn thanh toán',
  startDate: '2027-03-01',
  endDate: '2028-06-30',
  paymentTerms: 'Thanh toán trong 45 ngày',
  attachments: [{ id: 'a1', fileName: 'phu-luc.pdf' }]
});

test('complete addendum can be submitted', () => {
  const result = validateAddendumDraft(validAddendum());
  assert.equal(result.isValid, true);
  assert.deepEqual(result.errors, {});
});

test('addendum without change type, content or effective date is invalid', () => {
  const result = validateAddendumDraft({ ...validAddendum(), changeTypes: [], serviceTerms: ' ', startDate: null });
  assert.equal(result.isValid, false);
  assert.ok(result.errors.changeTypes);
  assert.ok(result.errors.content);
  assert.ok(result.errors.effectiveDate);
});

test('renewal needs a new end date and payment change needs new terms', () => {
  const result = validateAddendumDraft({ ...validAddendum(), endDate: null, paymentTerms: '' });
  assert.ok(result.errors.newEndDate);
  assert.ok(result.errors.newPaymentTerms);
});

test('unit price change does not need an end date or payment terms', () => {
  const result = validateAddendumDraft({ ...validAddendum(), changeTypes: ['UnitPrice'], endDate: null, paymentTerms: null });
  assert.equal(result.isValid, true);
});

test('addendum needs an attachment and an active customer (CTR-02)', () => {
  const result = validateAddendumDraft({
    ...validAddendum(),
    attachments: [],
    customer: { id: 'c1', name: 'Công ty A', status: 'Suspended' }
  });
  assert.ok(result.errors.files);
  assert.ok(result.errors.customer);
});

test('missing addendum is invalid', () => {
  assert.equal(validateAddendumDraft(null).isValid, false);
});
