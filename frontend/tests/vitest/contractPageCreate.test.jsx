import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import ContractPage from '../../src/pages/ContractPage';
import ToastHost from '../../src/components/ui/ToastHost';
import { ApiError, apiFetch } from '../../src/services/api';

vi.mock('../../src/services/api', async (original) => ({ ...(await original()), apiFetch: vi.fn() }));

const customer = { id: 'c1', code: 'KH-0001', name: 'Công ty Biển Xanh', taxCode: '0312345678', status: 'Active' };
const posts = () => apiFetch.mock.calls.filter(([path, options]) => path === '/api/v1/contracts' && options?.method === 'POST');
const keyOfPost = (index) => posts()[index][1].headers['Idempotency-Key'];
const save = () => fireEvent.click(screen.getByRole('button', { name: 'Lưu nháp' }));

function answerPostWith(error) {
  apiFetch.mockImplementation((path, options) =>
    options?.method === 'POST' ? Promise.reject(error) : Promise.resolve([customer]));
}

async function openFilledForm() {
  render(<><ToastHost /><ContractPage preSelectedCustomer={customer} /></>);
  await waitFor(() => expect(apiFetch).toHaveBeenCalled());
  const type = (label, value) => fireEvent.change(screen.getByLabelText(label), { target: { value } });
  type(/^Tên hợp đồng/, 'Hợp đồng vận chuyển');
  type(/^Ngày bắt đầu/, '01/12/2026');
  type(/^Ngày kết thúc/, '30/11/2027');
  type(/^Giá trị hợp đồng/, '1000000');
  document.querySelectorAll('textarea').forEach((area) => fireEvent.change(area, { target: { value: 'Điều khoản' } }));
}

beforeEach(() => vi.resetAllMocks());
afterEach(cleanup);

describe('ContractPage create form', () => {
  it('keeps the key when saving again and uses a new one when the form is reopened', async () => {
    answerPostWith(new Error('network'));
    await openFilledForm();
    save();
    await waitFor(() => expect(posts()).toHaveLength(1));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Lưu nháp' }).disabled).toBe(false));
    save();
    await waitFor(() => expect(posts()).toHaveLength(2));
    cleanup();
    await openFilledForm();
    save();
    await waitFor(() => expect(posts()).toHaveLength(3));

    expect(keyOfPost(0)).toMatch(/^[0-9a-f-]{36}$/);
    expect(keyOfPost(1)).toBe(keyOfPost(0));
    expect(keyOfPost(2)).not.toBe(keyOfPost(0));
  });

  it('tells the user that the earlier save succeeded when the content changed', async () => {
    answerPostWith(new ApiError(409, 'Khóa lưu đã được dùng', {}));
    await openFilledForm();
    save();

    expect(await screen.findByText('Hợp đồng đã được lưu trước đó')).toBeTruthy();
  });
});
