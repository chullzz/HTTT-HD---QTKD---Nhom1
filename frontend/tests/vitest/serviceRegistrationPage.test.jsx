import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import ServiceRegistrationPage from '../../src/pages/ServiceRegistrationPage';
import { ApiError, apiFetch } from '../../src/services/api';

vi.mock('../../src/services/api', async (original) => ({ ...(await original()), apiFetch: vi.fn() }));

const receipt = { id: 'r1', requestCode: 'YC-2026-0001' };
const values = {
  taxCode: '0312345678', companyName: 'Công ty Biển Xanh', address: 'Quận 4', representative: 'Trần Nam',
  contactName: 'Lê Hoa', contactPhone: '0909123456', contactEmail: 'hoa@bienxanh.vn', serviceNeeds: 'Lưu kho',
};
const fill = () => Object.entries(values).forEach(([name, value]) =>
  fireEvent.change(document.querySelector(`[name="${name}"]`), { target: { value } }));
const submit = () => fireEvent.submit(document.querySelector('form'));
const keyOfCall = (index) => apiFetch.mock.calls[index][1].headers['Idempotency-Key'];

beforeEach(() => vi.resetAllMocks());
afterEach(cleanup);

describe('ServiceRegistrationPage', () => {
  it('keeps the key when retrying and uses a new one for another request', async () => {
    apiFetch.mockRejectedValueOnce(new Error('network')).mockResolvedValue(receipt);
    render(<ServiceRegistrationPage />);
    fill();
    submit();
    await screen.findByRole('alert');
    submit();
    fireEvent.click(await screen.findByRole('button', { name: 'Gửi yêu cầu khác' }));
    fill();
    submit();
    await waitFor(() => expect(apiFetch).toHaveBeenCalledTimes(3));

    expect(keyOfCall(0)).toMatch(/^[0-9a-f-]{36}$/);
    expect(keyOfCall(1)).toBe(keyOfCall(0));
    expect(keyOfCall(2)).not.toBe(keyOfCall(0));
  });

  it('explains that the earlier request was received when the content changed', async () => {
    apiFetch.mockRejectedValue(new ApiError(409, 'Trùng khóa', {}));
    render(<ServiceRegistrationPage />);
    fill();
    submit();

    expect((await screen.findByRole('alert')).textContent).toContain('đã được tiếp nhận với nội dung cũ');
  });
});
