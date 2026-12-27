import test from 'node:test';
import assert from 'node:assert/strict';
import { getReasonModalCopy, normalizeApproveNote } from '../src/services/approvalCopy.js';

test('Addendum reject copy mentions parent contract stays unchanged and omits internal rule codes', () => {
  const copy = getReasonModalCopy('Addendum', 'reject');
  assert.match(copy.title, /phụ lục hợp đồng/i);
  assert.match(copy.policyBody, /hợp đồng gốc giữ nguyên/i);
  assert.doesNotMatch(copy.policyTitle, /APR-|ADR /);
  assert.doesNotMatch(copy.policyBody, /APR-|ADR /);
  assert.ok(copy.quickTemplates.length > 0);
});

test('Addendum revision copy mentions returning to owner and restarting from first step', () => {
  const copy = getReasonModalCopy('Addendum', 'revision');
  assert.match(copy.title, /phụ lục hợp đồng/i);
  assert.match(copy.policyBody, /người phụ trách/i);
  assert.match(copy.policyBody, /từ bước đầu/i);
  assert.doesNotMatch(copy.policyTitle, /APR-|ADR /);
});

test('PriceList reject copy allows editing and resubmitting', () => {
  const copy = getReasonModalCopy('PriceList', 'reject');
  assert.match(copy.title, /bảng giá/i);
  assert.match(copy.policyBody, /sửa và gửi duyệt lại/i);
});

test('PaymentSheet copy returns to the accountant and does not reuse contract templates', () => {
  const revision = getReasonModalCopy('PaymentSheet', 'revision');
  const reject = getReasonModalCopy('PaymentSheet', 'reject');
  assert.match(revision.policyBody, /Nhân viên Kế toán/);
  assert.match(reject.policyBody, /không thể gửi duyệt lại/i);
  assert.doesNotMatch([...revision.quickTemplates, ...reject.quickTemplates].join(' '), /điều khoản|Giấy phép/i);
});

test('Contract reject copy terminates permanently without internal rule codes', () => {
  const copy = getReasonModalCopy('Contract', 'reject');
  assert.match(copy.title, /hợp đồng/i);
  assert.match(copy.policyBody, /không thể gửi duyệt lại/i);
  assert.doesNotMatch(copy.policyTitle, /APR-|ADR /);
});

test('normalizeApproveNote returns null for blank text and trims valid text up to 1000 chars', () => {
  assert.equal(normalizeApproveNote(null), null);
  assert.equal(normalizeApproveNote('   \n\t '), null);
  assert.equal(normalizeApproveNote('  Đồng ý gia hạn hợp đồng  '), 'Đồng ý gia hạn hợp đồng');
  assert.equal(normalizeApproveNote('x'.repeat(1200)).length, 1000);
});
