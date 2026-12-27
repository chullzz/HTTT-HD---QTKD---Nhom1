import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import CustomerFeedbackSection from '../../src/components/payment-sheets/CustomerFeedbackSection';
import CustomerPendingDocumentsPage from '../../src/pages/customer-portal/CustomerPendingDocumentsPage';
import {
  confirmCustomerPendingDocument,
  getCustomerFeedbacks,
  getCustomerPendingDocumentDetail,
  getCustomerPendingDocuments,
  submitCustomerDocumentFeedback,
} from '../../src/services/customerApi';

vi.mock('../../src/services/customerApi', () => ({
  isCustomerAuthenticated: () => true,
  getCustomerAccount: () => ({ id: 'acc-1', contactName: 'Nguyễn Khách Hàng', email: 'portal@demo.vn' }),
  customerLogout: vi.fn(),
  createIdempotencyKey: () => 'idem-key-1',
  confirmCustomerPendingDocument: vi.fn(),
  downloadCustomerFeedbackAttachment: vi.fn(),
  downloadCustomerPendingAttachment: vi.fn(),
  getCustomerFeedbacks: vi.fn(),
  getCustomerPendingDocumentDetail: vi.fn(),
  getCustomerPendingDocuments: vi.fn(),
  submitCustomerDocumentFeedback: vi.fn(),
}));

const pendingItem = {
  documentType: 'PaymentSheet',
  documentId: 's1',
  documentCode: 'TT-2026-0010',
  title: 'Kỳ 11/2026',
  status: 'WaitingCustomer',
  sentAt: '2026-12-01T02:00:00Z',
  dueDate: null,
  version: 3,
  contentVersion: 3,
  allowedActions: ['Confirm', 'Feedback'],
  parentContractCode: 'HD-2026-0001',
};
const detail = {
  ...pendingItem,
  contractStatus: 'Active',
  currency: 'VND',
  effectiveDate: '2026-11-01T00:00:00Z',
  expiryDate: '2026-11-30T00:00:00Z',
  attachments: [],
  feedbackHistory: [],
  paymentSheet: {
    subtotal: 1000000,
    totalTax: 80000,
    grandTotal: 1080000,
    isAdjustment: false,
    lines: [{
      id: 'l1', serviceCode: 'DV-01', serviceName: 'Bốc xếp container', priceListCode: 'BG-1', priceListVersion: 1,
      unit: 'Cont', quantity: 10, unitPrice: 100000, lineTotal: 1000000, taxRate: 0.08, taxAmount: 80000,
    }],
  },
};

beforeEach(() => {
  vi.resetAllMocks();
  getCustomerPendingDocuments.mockResolvedValue({ items: [pendingItem], totalCount: 1 });
  getCustomerFeedbacks.mockResolvedValue({ items: [], totalCount: 0 });
  getCustomerPendingDocumentDetail.mockResolvedValue(detail);
});
afterEach(cleanup);

const renderAt = (path) => render(
  <MemoryRouter initialEntries={[path]}>
    <Routes>
      <Route path="/cong-khach-hang/ho-so-cho-xu-ly" element={<CustomerPendingDocumentsPage />} />
      <Route path="/cong-khach-hang/ho-so-cho-xu-ly/:documentType/:documentId" element={<CustomerPendingDocumentsPage />} />
    </Routes>
  </MemoryRouter>,
);

it('lists a payment sheet waiting for reconciliation', async () => {
  renderAt('/cong-khach-hang/ho-so-cho-xu-ly');

  const link = await screen.findByRole('link', { name: 'TT-2026-0010' });
  expect(link.getAttribute('href')).toBe('/cong-khach-hang/ho-so-cho-xu-ly/PaymentSheet/s1');
  expect(screen.getByText('Chờ đối soát bảng thanh toán')).toBeTruthy();
});

it('shows the lines and confirms the version on screen', async () => {
  confirmCustomerPendingDocument.mockResolvedValue({
    documentCode: 'TT-2026-0010', confirmedAt: '2026-12-02T02:00:00Z', confirmedVersion: 3, nextStep: 'Kế toán sẽ trình duyệt.',
  });
  renderAt('/cong-khach-hang/ho-so-cho-xu-ly/PaymentSheet/s1');

  expect(await screen.findByText('Bốc xếp container')).toBeTruthy();
  expect(screen.getByText('1.080.000,00 ₫')).toBeTruthy();
  fireEvent.click(screen.getByRole('button', { name: 'Xác nhận bảng thanh toán' }));
  fireEvent.click(screen.getAllByRole('button', { name: 'Xác nhận bảng thanh toán' }).at(-1));

  expect(await screen.findByText('Đã xác nhận bảng thanh toán TT-2026-0010 thành công')).toBeTruthy();
  expect(confirmCustomerPendingDocument).toHaveBeenCalledWith(
    'PaymentSheet', 's1', expect.objectContaining({ expectedVersion: 3 }), 'idem-key-1');
});

async function openConfirmDialog() {
  renderAt('/cong-khach-hang/ho-so-cho-xu-ly/PaymentSheet/s1');
  fireEvent.click(await screen.findByRole('button', { name: 'Xác nhận bảng thanh toán' }));
  return within(screen.getByRole('dialog'));
}

it('closes the shared confirm dialog on Esc without confirming', async () => {
  await openConfirmDialog();

  fireEvent.keyDown(window, { key: 'Escape' });

  expect(screen.queryByRole('dialog')).toBeNull();
  expect(confirmCustomerPendingDocument).not.toHaveBeenCalled();
});

it('focuses the confirm button for Enter, sends the note and locks while sending', async () => {
  confirmCustomerPendingDocument.mockReturnValue(new Promise(() => {}));
  const dialog = await openConfirmDialog();
  const confirm = dialog.getByRole('button', { name: 'Xác nhận bảng thanh toán' });
  expect(document.activeElement).toBe(confirm);

  fireEvent.change(dialog.getByLabelText(/Ghi chú kèm theo/), { target: { value: ' Xuất hóa đơn sớm ' } });
  fireEvent.click(confirm);

  expect(confirmCustomerPendingDocument).toHaveBeenCalledWith(
    'PaymentSheet', 's1', expect.objectContaining({ note: 'Xuất hóa đơn sớm' }), 'idem-key-1');
  expect((await dialog.findByRole('button', { name: 'Đang ghi nhận...' })).disabled).toBe(true);
  fireEvent.keyDown(window, { key: 'Escape' });
  expect(screen.getByRole('dialog')).toBeTruthy();
});

it('labels a cancellation sheet with its original and reason', async () => {
  getCustomerPendingDocumentDetail.mockResolvedValue({
    ...detail,
    paymentSheet: {
      ...detail.paymentSheet, isAdjustment: true, adjustmentKind: 'Cancellation', adjustmentReason: 'Lập nhầm kỳ',
      originalPaymentSheetCode: 'TT-2026-0001', lines: [],
    },
  });
  renderAt('/cong-khach-hang/ho-so-cho-xu-ly/PaymentSheet/s1');

  expect(await screen.findByText('Bảng hủy')).toBeTruthy();
  expect(screen.getByText('TT-2026-0001')).toBeTruthy();
  expect(screen.getByText(/Lý do: Lập nhầm kỳ/)).toBeTruthy();
});

it('sends feedback to the accounting department', async () => {
  submitCustomerDocumentFeedback.mockResolvedValue({ requestCode: 'YC-2026-0009' });
  renderAt('/cong-khach-hang/ho-so-cho-xu-ly/PaymentSheet/s1');

  fireEvent.click(await screen.findByRole('button', { name: 'Phản hồi / Báo sai số liệu' }));
  const content = screen.getByLabelText(/Ý kiến \/ Lý do/);
  fireEvent.change(content, { target: { value: 'Sai đơn giá.' } });
  fireEvent.submit(content.closest('form'));

  expect(await screen.findByText(/YC-2026-0009/)).toBeTruthy();
  expect(screen.getByText(/Chờ bộ phận Kế toán xử lý/)).toBeTruthy();
  await waitFor(() => expect(submitCustomerDocumentFeedback).toHaveBeenCalledTimes(1));
  expect(submitCustomerDocumentFeedback.mock.calls[0][2].get('expectedVersion')).toBe('3');
});

it('shows the customer feedback to the accountant', () => {
  render(
    <CustomerFeedbackSection
      sheet={{
        id: 's1',
        customerFeedbacks: [{
          id: 'f1', requestCode: 'YC-2026-0009', feedbackTypeLabel: 'Đề nghị kiểm tra giá trị / thanh toán',
          targetSection: 'Dòng 1', content: 'Sai đơn giá.', createdAt: '2026-12-02T02:00:00Z',
          attachments: [{ id: 'a1', fileName: 'minh-chung.pdf', sizeBytes: 10 }],
        }],
      }}
    />,
  );

  expect(screen.getByText('YC-2026-0009')).toBeTruthy();
  expect(screen.getByText('Sai đơn giá.')).toBeTruthy();
  expect(screen.getByRole('button', { name: 'minh-chung.pdf' })).toBeTruthy();
});
