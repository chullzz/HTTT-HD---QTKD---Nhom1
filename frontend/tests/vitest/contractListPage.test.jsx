import React from 'react';
import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import ContractListPage from '../../src/pages/ContractListPage';
import { apiFetch } from '../../src/services/api';

vi.mock('../../src/services/api', async (importOriginal) => ({
  ...(await importOriginal()),
  apiFetch: vi.fn(),
}));

beforeEach(() => vi.resetAllMocks());
afterEach(cleanup);

const open = () => render(<MemoryRouter><ContractListPage /></MemoryRouter>);

it('shows loading, then the empty state', async () => {
  let finish;
  apiFetch.mockReturnValue(new Promise((resolve) => { finish = resolve; }));
  open();
  expect(screen.getByText('Đang tải danh sách hợp đồng…')).toBeTruthy();
  expect(screen.queryByText('Chưa có hợp đồng nào.')).toBeNull();

  finish([]);
  expect(await screen.findByText('Chưa có hợp đồng nào.')).toBeTruthy();
  expect(screen.queryByText('Đang tải danh sách hợp đồng…')).toBeNull();
});

it('shows only the error when loading fails, and loads again on retry', async () => {
  apiFetch.mockRejectedValueOnce(new Error('Mất kết nối.')).mockResolvedValue([]);
  open();
  expect((await screen.findByRole('alert')).textContent).toContain('Không tải được danh sách hợp đồng');
  expect(screen.queryByText('Chưa có hợp đồng nào.')).toBeNull();

  fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }));
  expect(await screen.findByText('Chưa có hợp đồng nào.')).toBeTruthy();
  expect(screen.queryByRole('alert')).toBeNull();
});
