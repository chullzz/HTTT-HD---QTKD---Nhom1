import React from 'react';
import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import CustomerDocumentsPage from '../../src/pages/CustomerDocumentsPage';
import { apiFetch } from '../../src/services/api';

vi.mock('../../src/services/api', async (importOriginal) => ({ ...(await importOriginal()), apiFetch: vi.fn() }));

const customer = { id: 'c1', code: 'KH-1', name: 'Tân Cảng', taxCode: '0300000001', status: 'Active' };
const documents = {
  customer,
  contracts: [
    { id: 'h1', code: 'HD-1', name: 'Vận chuyển', isAddendum: false, status: 'Active', effectiveDate: '2026-01-01T00:00:00Z', expiryDate: '2026-12-31T00:00:00Z', contractValue: 1000, currency: 'VND', ownerName: 'Minh Anh', canOpen: true },
    { id: 'h2', code: 'HD-2', name: 'Lưu kho', isAddendum: false, status: 'Draft', contractValue: null, currency: 'VND', ownerName: 'Văn Bình', canOpen: false },
  ],
  priceLists: [],
  paymentSheets: null,
};

beforeEach(() => {
  vi.resetAllMocks();
  apiFetch.mockImplementation(async (url) => (url.endsWith('/c1') ? documents : [customer]));
});
afterEach(cleanup);

it('picks a customer, then links only documents the viewer may open and hides forbidden groups', async () => {
  render(<MemoryRouter><CustomerDocumentsPage /></MemoryRouter>);
  fireEvent.click(await screen.findByRole('button', { name: 'Xem hồ sơ của Tân Cảng' }));

  expect((await screen.findByRole('link', { name: 'HD-1' })).getAttribute('href')).toBe('/hop-dong/h1');
  expect(screen.getByText('HD-2')).toBeTruthy();
  expect(screen.queryByRole('link', { name: 'HD-2' })).toBeNull();
  expect(screen.getByText('Khách hàng chưa có bảng giá.')).toBeTruthy();
  expect(screen.queryByText(/^Bảng thanh toán \(/)).toBeNull();
});

it('filters documents by keyword', async () => {
  render(<MemoryRouter initialEntries={['/ho-so-khach-hang?id=c1']}><CustomerDocumentsPage /></MemoryRouter>);
  await screen.findByText('HD-1');
  fireEvent.change(screen.getByLabelText('Lọc hồ sơ'), { target: { value: 'lưu kho' } });
  expect(screen.queryByText('HD-1')).toBeNull();
  expect(screen.getByText('HD-2')).toBeTruthy();
});
