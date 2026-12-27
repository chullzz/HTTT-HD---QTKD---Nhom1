import { describe, it } from 'node:test';
import assert from 'node:assert/strict';
import {
  buildCustomerReceivablesQuery,
  buildReceivableDetailQuery,
  buildReconciliationRequestsQuery,
  formatFileSize,
  getPaymentMethodLabel,
  getReceivableStatusMeta,
  getReconciliationStatusMeta,
  validateProofFiles,
} from '../src/services/customerPortalReceivables.js';

describe('customerPortalReceivables helpers', () => {
  it('builds receivables and reconciliation query strings cleanly', () => {
    assert.equal(
      buildCustomerReceivablesQuery({
        fromDate: '2026-01-01',
        toDate: '2026-01-31',
        paymentSheetId: 'ps-1',
        status: 'Overdue',
      }),
      'fromDate=2026-01-01&toDate=2026-01-31&paymentSheetId=ps-1&status=Overdue'
    );
    assert.equal(buildCustomerReceivablesQuery({}), '');
    assert.equal(
      buildReceivableDetailQuery({ paidFrom: '2026-02-01', paidTo: '2026-02-28' }),
      'paidFrom=2026-02-01&paidTo=2026-02-28'
    );
    assert.equal(
      buildReconciliationRequestsQuery({ requestCode: ' YC-2026-0001 ', status: 'InProgress' }),
      'requestCode=YC-2026-0001&status=InProgress'
    );
  });

  it('maps receivable, reconciliation, and payment method metadata', () => {
    assert.deepEqual(getReceivableStatusMeta('Overdue'), { badge: 'error', label: 'Quá hạn' });
    assert.deepEqual(getReceivableStatusMeta('Settled'), { badge: 'active', label: 'Đã thanh toán' });
    assert.deepEqual(getReconciliationStatusMeta('Submitted'), { badge: 'warning', label: 'Chờ tiếp nhận' });
    assert.deepEqual(getReconciliationStatusMeta('Resolved'), { badge: 'active', label: 'Đã xử lý' });
    assert.equal(getPaymentMethodLabel('BankTransfer'), 'Chuyển khoản ngân hàng');
    assert.equal(getPaymentMethodLabel(''), '—');
  });

  it('validates proof file extensions, sizes, and max count', () => {
    assert.deepEqual(
      validateProofFiles([{ name: 'unc.pdf', size: 2048 }, { name: 'bill.jpg', size: 1024 }]),
      []
    );

    const badExt = validateProofFiles([{ name: 'script.exe', size: 500 }]);
    assert.equal(badExt.length, 1);
    assert.match(badExt[0], /sai định dạng/i);

    const tooLarge = validateProofFiles([{ name: 'huge.pdf', size: 11 * 1024 * 1024 }]);
    assert.equal(tooLarge.length, 1);
    assert.match(tooLarge[0], /10 MB/);

    const emptyFile = validateProofFiles([{ name: 'empty.pdf', size: 0 }]);
    assert.equal(emptyFile.length, 1);
    assert.match(emptyFile[0], /không có nội dung/i);

    const tooMany = validateProofFiles(
      Array.from({ length: 11 }, (_, idx) => ({ name: `f-${idx}.pdf`, size: 100 }))
    );
    assert.equal(tooMany.length, 1);
    assert.match(tooMany[0], /tối đa 10 tệp/i);
  });

  it('formats file sizes for display', () => {
    assert.equal(formatFileSize(512), '512 B');
    assert.equal(formatFileSize(2048), '2.0 KB');
    assert.equal(formatFileSize(2 * 1024 * 1024), '2.00 MB');
  });
});
