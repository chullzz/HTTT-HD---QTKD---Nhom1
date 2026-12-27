import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import CustomerReceivablesPage from '../../src/pages/customer-portal/CustomerReceivablesPage';
import ToastHost from '../../src/components/ui/ToastHost';
import { dismissToast } from '../../src/services/feedback';
import {
  getCustomerReceivableDetail,
  getCustomerReceivableReconciliationDetail,
  getCustomerReceivableReconciliations,
  getCustomerReceivables,
  submitCustomerReceivableReconciliation,
} from '../../src/services/customerApi';

vi.mock('../../src/services/customerApi', () => ({
  isCustomerAuthenticated: () => true,
  getCustomerAccount: () => ({ id: 'acc-1', contactName: 'Nguyễn Khách Hàng', email: 'portal@demo.vn' }),
  customerLogout: vi.fn(),
  createIdempotencyKey: vi.fn(() => 'idem-key-1'),
  getCustomerReceivables: vi.fn(),
  getCustomerReceivableDetail: vi.fn(),
  downloadCustomerReceivablePaymentAttachment: vi.fn(),
  submitCustomerReceivableReconciliation: vi.fn(),
  getCustomerReceivableReconciliations: vi.fn(),
  getCustomerReceivableReconciliationDetail: vi.fn(),
  addCustomerReceivableReconciliationMessage: vi.fn(),
  downloadCustomerReconciliationAttachment: vi.fn(),
}));

const sampleList = {
  summary: {
    totalReceivable: 15000000,
    totalPaid: 5000000,
    totalRemaining: 10000000,
    overdueAmount: 10000000,
    overdueCount: 1,
    dueSoonCount: 0,
    nextDueDate: '2026-12-20T00:00:00Z',
    totalCount: 2,
  },
  items: [
    {
      id: 'rec-1',
      paymentSheetId: 'ps-1',
      paymentSheetCode: 'TT-2026-0001',
      contractId: 'c-1',
      contractCode: 'HD-2026-0001',
      contractName: 'Hợp đồng cảng biển',
      periodId: 'p-1',
      periodName: 'Kỳ 11/2026',
      periodStart: '2026-11-01T00:00:00Z',
      periodEnd: '2026-11-30T00:00:00Z',
      totalAmount: 10000000,
      paidAmount: 0,
      remainingAmount: 10000000,
      dueDate: '2026-12-20T00:00:00Z',
      status: 'Overdue',
      paymentCount: 0,
      lastPaidAt: null,
      openReconciliationCount: 0,
    },
  ],
  paymentSheetOptions: [
    {
      paymentSheetId: 'ps-1',
      paymentSheetCode: 'TT-2026-0001',
      receivableId: 'rec-1',
      contractCode: 'HD-2026-0001',
      periodName: 'Kỳ 11/2026',
    },
  ],
};

function renderPage(initialEntry = '/cong-khach-hang/cong-no') {
  return render(
    <MemoryRouter initialEntries={[initialEntry]}>
      <Routes>
        <Route path="/cong-khach-hang/cong-no" element={<CustomerReceivablesPage />} />
        <Route path="/cong-khach-hang/cong-no/:receivableId" element={<CustomerReceivablesPage />} />
      </Routes>
      <ToastHost />
    </MemoryRouter>
  );
}

afterEach(() => {
  cleanup();
  dismissToast();
});

describe('CustomerReceivablesPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    localStorage.clear();
    getCustomerReceivables.mockResolvedValue(sampleList);
    getCustomerReceivableReconciliations.mockResolvedValue({ items: [], totalCount: 0 });
  });

  it('renders receivable summary strip, table row, and filters by payment sheet', async () => {
    renderPage();

    await waitFor(() => expect(screen.getByText('TT-2026-0001')).toBeTruthy());
    expect(screen.getByText('15.000.000')).toBeTruthy();
    expect(screen.getByText('1 khoản quá hạn')).toBeTruthy();

    const sheetSelect = screen.getByLabelText('Bảng thanh toán');
    fireEvent.change(sheetSelect, { target: { value: 'ps-1' } });

    await waitFor(() =>
      expect(getCustomerReceivables).toHaveBeenCalledWith(
        expect.objectContaining({ paymentSheetId: 'ps-1' })
      )
    );
  });

  it('submits reconciliation request with stable Idempotency-Key across retry', async () => {
    submitCustomerReceivableReconciliation
      .mockRejectedValueOnce(new Error('Lỗi kết nối tạm thời'))
      .mockResolvedValueOnce({
        id: 'req-1',
        requestCode: 'YC-2026-0099',
        receivableId: 'rec-1',
        paymentSheetId: 'ps-1',
        paymentSheetCode: 'TT-2026-0001',
        contractCode: 'HD-2026-0001',
        periodName: 'Kỳ 11/2026',
        totalAmount: 10000000,
        paidAmount: 0,
        remainingAmount: 10000000,
        dueDate: '2026-12-20T00:00:00Z',
        receivableStatus: 'Overdue',
        paymentRecordReference: null,
        content: 'Đã chuyển khoản ngày 19/12, gửi UNC đối chiếu.',
        status: 'Submitted',
        assignedToName: 'Thu Hương',
        resolutionResult: null,
        resolvedByName: null,
        resolvedAt: null,
        attachments: [],
        exchanges: [],
        createdAt: '2026-12-26T10:00:00Z',
        updatedAt: null,
      });
    getCustomerReceivableReconciliationDetail.mockResolvedValue({
      id: 'req-1',
      requestCode: 'YC-2026-0099',
      receivableId: 'rec-1',
      paymentSheetId: 'ps-1',
      paymentSheetCode: 'TT-2026-0001',
      contractCode: 'HD-2026-0001',
      periodName: 'Kỳ 11/2026',
      totalAmount: 10000000,
      paidAmount: 0,
      remainingAmount: 10000000,
      dueDate: '2026-12-20T00:00:00Z',
      receivableStatus: 'Overdue',
      paymentRecordReference: null,
      content: 'Đã chuyển khoản ngày 19/12, gửi UNC đối chiếu.',
      status: 'Submitted',
      assignedToName: 'Thu Hương',
      resolutionResult: null,
      resolvedByName: null,
      resolvedAt: null,
      attachments: [],
      exchanges: [],
      createdAt: '2026-12-26T10:00:00Z',
      updatedAt: null,
    });

    renderPage();
    await waitFor(() => expect(screen.getByText('TT-2026-0001')).toBeTruthy());

    fireEvent.click(screen.getByRole('button', { name: 'Đối chiếu' }));

    const contentArea = screen.getByPlaceholderText(/Mô tả rõ khoản chênh lệch/i);
    fireEvent.change(contentArea, {
      target: { value: 'Đã chuyển khoản ngày 19/12, gửi UNC đối chiếu.' },
    });

    // Lần 1 gặp lỗi -> giữ nguyên Idempotency-Key để thử lại
    fireEvent.click(screen.getByRole('button', { name: 'Gửi đề nghị đối chiếu' }));
    await waitFor(() => expect(screen.getByText('Lỗi kết nối tạm thời')).toBeTruthy());

    // Lần 2 thành công với cùng Idempotency-Key
    fireEvent.click(screen.getByRole('button', { name: 'Gửi đề nghị đối chiếu' }));
    await waitFor(() => expect(screen.getByText(/Đã tiếp nhận đề nghị đối chiếu công nợ mã YC-2026-0099/)).toBeTruthy());

    expect(submitCustomerReceivableReconciliation).toHaveBeenCalledTimes(2);
    expect(submitCustomerReceivableReconciliation.mock.calls[0][1]).toBe('idem-key-1');
    expect(submitCustomerReceivableReconciliation.mock.calls[1][1]).toBe('idem-key-1');
  });

  it('displays receivable detail with payment history and tracks exchanges & resolution result', async () => {
    getCustomerReceivableDetail.mockResolvedValue({
      id: 'rec-1',
      paymentSheetId: 'ps-1',
      paymentSheetCode: 'TT-2026-0001',
      paymentSheetStatus: 'Published',
      contractId: 'c-1',
      contractCode: 'HD-2026-0001',
      contractName: 'Hợp đồng cảng biển',
      periodId: 'p-1',
      periodName: 'Kỳ 11/2026',
      periodStart: '2026-11-01T00:00:00Z',
      periodEnd: '2026-11-30T00:00:00Z',
      totalAmount: 10000000,
      paidAmount: 4000000,
      remainingAmount: 6000000,
      dueDate: '2026-12-30T00:00:00Z',
      status: 'PartiallyPaid',
      totalPaymentCount: 1,
      payments: [
        {
          id: 'pay-1',
          referenceKey: 'pay-1',
          paidAt: '2026-12-10T00:00:00Z',
          amount: 4000000,
          method: 'BankTransfer',
          documentNumber: 'UNC-1012',
          note: 'Thanh toán đợt 1',
          recordedAt: '2026-12-10T08:00:00Z',
          attachments: [
            {
              id: 'att-1',
              fileName: 'unc-1012.pdf',
              contentType: 'application/pdf',
              sizeBytes: 2048,
              uploadedAt: '2026-12-10T08:00:00Z',
            },
          ],
        },
      ],
      reconciliationRequests: [
        {
          id: 'req-1',
          requestCode: 'YC-2026-0055',
          receivableId: 'rec-1',
          paymentSheetId: 'ps-1',
          paymentSheetCode: 'TT-2026-0001',
          paymentRecordReference: 'pay-1',
          content: 'Kiểm tra UNC-1012',
          status: 'Resolved',
          assignedToName: 'Thu Hương',
          resolutionResult: 'Đã đối chiếu khớp sao kê ngân hàng.',
          resolvedAt: '2026-12-12T09:00:00Z',
          attachmentCount: 1,
          exchangeCount: 2,
          createdAt: '2026-12-11T09:00:00Z',
          updatedAt: '2026-12-12T09:00:00Z',
        },
      ],
    });

    renderPage('/cong-khach-hang/cong-no/rec-1');

    await waitFor(() => expect(screen.getByText('UNC-1012')).toBeTruthy());
    expect(screen.getByText('unc-1012.pdf')).toBeTruthy();
    expect(screen.getByText('YC-2026-0055')).toBeTruthy();
    expect(screen.getByText(/Đã đối chiếu khớp sao kê ngân hàng/)).toBeTruthy();
  });
});
