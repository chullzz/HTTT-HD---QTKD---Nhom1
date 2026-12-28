import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import SigningSessionCard from '../../src/components/signing/SigningSessionCard';
import PendingSigningPage from '../../src/pages/PendingSigningPage';
import { apiFetch, ApiError } from '../../src/services/api';

vi.mock('../../src/services/api', async (importOriginal) => ({ ...(await importOriginal()), apiFetch: vi.fn() }));

const session = (overrides) => ({
  id: 's1', code: 'KS-1', status: 'Signing', createdAtUtc: '2026-12-28T02:00:00Z', failureReason: null,
  canSign: false, canCancel: true, canResend: false,
  signRounds: [{ order: 1, partyLabel: 'Ban Giám đốc', signerName: 'Đức Hùng', status: 'InProgress', signedAtUtc: null }],
  ...overrides,
});
const documentSessions = (current, documentStatus = 'Approved') => ({
  documentCode: 'HD-1', documentStatus, currentSession: current, history: current ? [{ ...current }] : [],
});

beforeEach(() => vi.resetAllMocks());
afterEach(cleanup);

const open = (props) => render(
  <MemoryRouter><SigningSessionCard documentType="Contract" documentId="d1" {...props} /></MemoryRouter>,
);

it('owner cancels a running session only after giving a reason', async () => {
  const onChanged = vi.fn();
  let current = session();
  apiFetch.mockImplementation(async (url, options) => {
    if (options?.method === 'POST') current = session({ status: 'Cancelled', canCancel: false, failureReason: 'Đổi người ký.' });
    return documentSessions(current);
  });
  open({ onChanged });

  fireEvent.click(await screen.findByRole('button', { name: 'Hủy phiên ký' }));
  const confirm = screen.getByRole('button', { name: 'Xác nhận hủy phiên ký' });
  expect(confirm.disabled).toBe(true);
  fireEvent.change(screen.getByLabelText(/Lý do cụ thể/), { target: { value: 'Đổi người ký.' } });
  fireEvent.click(confirm);

  await waitFor(() => expect(apiFetch).toHaveBeenCalledWith('/api/v1/signing-sessions/s1/cancel',
    { method: 'POST', body: JSON.stringify({ reason: 'Đổi người ký.' }) }));
  expect(await screen.findByText('Hủy ký')).toBeTruthy();
  expect(onChanged).toHaveBeenCalledOnce();
  expect(screen.queryByRole('button', { name: 'Hủy phiên ký' })).toBeNull();
});

it('viewer who does not own the document gets the entry link but no cancel button', async () => {
  apiFetch.mockResolvedValue(documentSessions(session({ canCancel: false, canSign: true })));
  open();
  expect((await screen.findByRole('link', { name: 'Mở để ký' })).getAttribute('href')).toBe('/ky-dien-tu/s1');
  expect(screen.queryByRole('button', { name: 'Hủy phiên ký' })).toBeNull();
});

it('offers resend only when the send-for-signing button is not available', async () => {
  const cancelled = session({ status: 'Cancelled', canCancel: false, canResend: true });
  apiFetch.mockResolvedValue(documentSessions(cancelled, 'Active'));
  open();
  expect(await screen.findByRole('button', { name: 'Gửi lại phiên ký' })).toBeTruthy();
  cleanup();

  apiFetch.mockResolvedValue(documentSessions(cancelled, 'Approved'));
  open();
  await screen.findByRole('link', { name: 'Mở phiên ký' });
  expect(screen.queryByRole('button', { name: 'Gửi lại phiên ký' })).toBeNull();
});

it('hides itself without a session or without permission', async () => {
  apiFetch.mockResolvedValueOnce(documentSessions(null));
  const { container } = open();
  await waitFor(() => expect(apiFetch).toHaveBeenCalledTimes(1));
  expect(container.textContent).toBe('');
  cleanup();

  apiFetch.mockRejectedValueOnce(new ApiError(403, 'Không có quyền'));
  const second = open();
  await waitFor(() => expect(apiFetch).toHaveBeenCalledTimes(2));
  await Promise.resolve();
  expect(second.container.textContent).toBe('');
});

it('lists sessions waiting for the signed-in director', async () => {
  apiFetch.mockResolvedValue([{ id: 's1', documentCode: 'HD-1', documentName: 'Vận chuyển', documentTypeName: 'Hợp đồng', customerName: 'Tân Cảng', roundOrder: 1, roundCount: 2, createdAtUtc: '2026-12-28T02:00:00Z' }]);
  render(<MemoryRouter><PendingSigningPage /></MemoryRouter>);
  expect(await screen.findByRole('button', { name: 'Mở để ký HD-1' })).toBeTruthy();
  expect(screen.getByText('1/2')).toBeTruthy();
});
