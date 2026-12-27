import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import PaymentSheetPage from '../../src/pages/PaymentSheetPage';
import ToastHost from '../../src/components/ui/ToastHost';
import { dismissToast } from '../../src/services/feedback';
import { getPaymentSheet, publishPaymentSheet } from '../../src/services/paymentSheetApi';
import { PERMISSIONS } from '../../src/services/permissions';

vi.mock('../../src/services/paymentSheetApi');
vi.mock('../../src/services/api', async (importOriginal) => ({
  ...(await importOriginal()),
  getCurrentUser: () => ({ id: 'u1', permissions: [PERMISSIONS.SettlementView, PERMISSIONS.SettlementCreate] }),
}));

const signed = {
  id: 's1',
  code: 'TT-2026-0001',
  status: 'SigningComplete',
  createdBy: 'u1',
  createdByName: 'Kế toán A',
  createdAt: '2026-12-01T00:00:00Z',
  customerCode: 'KH-1',
  customerName: 'Công ty Khách hàng',
  contractCode: 'HD-2026-0001',
  contractName: 'Hợp đồng lưu kho',
  paymentTerms: null,
  periodName: 'Kỳ 11',
  periodStart: '2026-11-01T00:00:00Z',
  periodEnd: '2026-11-30T00:00:00Z',
  subtotal: 1000,
  totalTax: 100,
  grandTotal: 1100,
  isAdjustment: false,
  lines: [],
  adjustments: [],
  signing: null,
  receivable: null,
};
const published = {
  ...signed,
  status: 'Published',
  receivable: { id: 'r1', totalAmount: 1100, paidAmount: 0, remainingAmount: 1100, dueDate: '2027-01-25', status: 'Outstanding' },
};

beforeEach(() => vi.resetAllMocks());
afterEach(() => {
  cleanup();
  dismissToast();
});

async function openAndConfirm() {
  render(
    <MemoryRouter initialEntries={['/bang-thanh-toan/s1']}>
      <Routes>
        <Route path="/bang-thanh-toan/:paymentSheetId" element={<PaymentSheetPage />} />
      </Routes>
      <ToastHost />
    </MemoryRouter>,
  );
  fireEvent.click(await screen.findByRole('button', { name: 'Phát hành' }));
  fireEvent.click(screen.getByRole('button', { name: 'Xác nhận phát hành' }));
}

it('publishes from the page and links to the new receivable', async () => {
  getPaymentSheet.mockResolvedValue(signed);
  publishPaymentSheet.mockResolvedValue(published);
  await openAndConfirm();

  const link = await screen.findByRole('link', { name: 'Xem khoản Công nợ' });
  expect(link.getAttribute('href')).toBe('#cong-no');
  expect(document.getElementById('cong-no')).toBeTruthy();
  expect(screen.getByText('Đã phát hành')).toBeTruthy();
  expect(screen.queryByRole('dialog')).toBeNull();
  expect(screen.queryByRole('button', { name: 'Phát hành' })).toBeNull();
});

it('warns that the page may be outdated when reloading fails and clears the warning after a successful reload', async () => {
  getPaymentSheet.mockResolvedValueOnce(signed).mockRejectedValueOnce(new Error('Mất mạng.')).mockResolvedValue(signed);
  publishPaymentSheet.mockRejectedValue(Object.assign(new Error('Lỗi máy chủ.'), { payload: {} }));
  await openAndConfirm();
  expect(await screen.findByText(/Mất mạng\..*có thể đã cũ/)).toBeTruthy();

  fireEvent.click(screen.getByRole('button', { name: 'Xác nhận phát hành' }));
  await waitFor(() => expect(screen.queryByText(/có thể đã cũ/)).toBeNull());
});
