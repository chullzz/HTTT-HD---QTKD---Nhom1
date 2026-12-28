import React from 'react';
import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import ContractPage from '../../src/pages/ContractPage';
import { apiFetch } from '../../src/services/api';

const { owner } = vi.hoisted(() => ({
  owner: { id: 'u1', fullName: 'Nguyễn Minh Anh', permissions: ['Contract.Submit', 'Contract.Cancel', 'Amendment.Update', 'Amendment.Submit'] },
}));
vi.mock('../../src/services/api', async (original) => ({
  ...(await original()), apiFetch: vi.fn(), getCurrentUser: () => owner, getDevUserId: () => owner.id,
}));

const contract = {
  id: 'hd1', code: 'HD-2026-0001', name: 'Hợp đồng vận chuyển', status: 'Draft', version: 1, owner, createdBy: owner,
  customer: { id: 'c1', code: 'KH-0001', name: 'Công ty Biển Xanh', taxCode: '0312345678', status: 'Active' },
  value: 1000000, currency: 'VND', startDate: '2026-12-01', endDate: '2027-11-30', createdAt: '2026-12-01T00:00:00Z',
  paymentTerms: 'Thanh toán 30 ngày', serviceTerms: 'Bốc xếp', attachments: [], addenda: [],
};
const addendum = {
  ...contract, code: 'HD-2026-0001-PL01', isAddendum: true, changeTypes: ['PaymentTerms'], content: 'Đổi thời hạn',
  parentContract: { id: 'hd0', code: 'HD-2026-0001' },
};

beforeEach(() => vi.resetAllMocks());
afterEach(cleanup);

describe('ContractPage actions on a draft', () => {
  it.each([
    ['Gửi duyệt', 'Xác nhận gửi duyệt', contract],
    ['Hủy hợp đồng', 'Xác nhận hủy hợp đồng', contract],
    ['Gửi duyệt', 'Xác nhận gửi duyệt', addendum],
    ['Hủy phụ lục', 'Xác nhận hủy phụ lục', addendum],
  ])('opens the confirmation dialog: %s → %s', async (action, confirmation, document) => {
    apiFetch.mockImplementation((path) => Promise.resolve(path === `/api/v1/contracts/${document.id}` ? document : []));
    render(<ContractPage contractId={document.id} />);
    fireEvent.click(await screen.findByRole('button', { name: action }));

    expect(screen.getByRole('button', { name: confirmation })).toBeTruthy();
  });
});
