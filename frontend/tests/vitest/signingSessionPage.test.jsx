import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import SigningSessionPage from '../../src/pages/SigningSessionPage';
import useAuthUser from '../../src/hooks/useAuthUser';
import {
  DEMO_SIGNING_SCENARIOS,
  declineDirectorSign,
  fetchInternalSigningPdfBlobUrl,
  fetchInternalSigningSession,
  initiateDirectorSign,
} from '../../src/services/signingApi';

vi.mock('../../src/hooks/useAuthUser', () => ({ default: vi.fn() }));
vi.mock('../../src/services/feedback', () => ({ showToast: vi.fn() }));
vi.mock('../../src/services/signingApi', async () => {
  const actual = await vi.importActual('../../src/services/signingApi');
  return {
    ...actual,
    fetchInternalSigningSession: vi.fn(),
    fetchInternalSigningPdfBlobUrl: vi.fn(),
    initiateDirectorSign: vi.fn(),
    declineDirectorSign: vi.fn(),
  };
});

function renderPage(initialEntry) {
  return render(
    <MemoryRouter initialEntries={[initialEntry]}>
      <Routes>
        <Route path="/ky-dien-tu/xem-truoc" element={<SigningSessionPage previewMode />} />
        <Route path="/ky-dien-tu/:sessionId" element={<SigningSessionPage />} />
      </Routes>
    </MemoryRouter>,
  );
}

afterEach(cleanup);

describe('SigningSessionPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    useAuthUser.mockReturnValue({
      user: { id: 'dir-1', permissions: ['Approval.Approve', 'Approval.View'] },
    });
    URL.createObjectURL = vi.fn(() => 'blob:mock-pdf');
    URL.revokeObjectURL = vi.fn();
    fetchInternalSigningPdfBlobUrl.mockResolvedValue('blob:live-pdf');
  });

  it('renders preview mode with scenario and actor selectors', async () => {
    renderPage('/ky-dien-tu/xem-truoc');

    await waitFor(() =>
      expect(screen.getByText('Chế độ xem trước giao diện ký điện tử (Nội bộ)')).toBeTruthy(),
    );
    expect(screen.getByLabelText('Chọn kịch bản Phiên ký mẫu')).toBeTruthy();
    expect(screen.getByLabelText('Chế độ quyền xem thử')).toBeTruthy();

    fireEvent.change(screen.getByLabelText('Chọn kịch bản Phiên ký mẫu'), {
      target: { value: DEMO_SIGNING_SCENARIOS[1].key },
    });
    expect(screen.getByLabelText('Chọn kịch bản Phiên ký mẫu').value).toBe(DEMO_SIGNING_SCENARIOS[1].key);
  });

  it('loads live session and pdf blob for designated director', async () => {
    fetchInternalSigningSession.mockResolvedValue({
      ...DEMO_SIGNING_SCENARIOS[0].session,
      id: 'sess-1',
      status: 'InProgress',
      signRounds: DEMO_SIGNING_SCENARIOS[0].session.signRounds.map((r) =>
        r.party === 'Director' ? { ...r, signerUserId: 'dir-1', status: 'Waiting' } : r,
      ),
    });

    renderPage('/ky-dien-tu/sess-1');

    await waitFor(() => expect(fetchInternalSigningSession).toHaveBeenCalledWith('sess-1', expect.any(Object)));
    await waitFor(() => expect(fetchInternalSigningPdfBlobUrl).toHaveBeenCalledWith('sess-1', expect.any(Object)));
    expect(screen.getAllByText(/HD-2026-0005/).length).toBeGreaterThan(0);
    expect(initiateDirectorSign).not.toHaveBeenCalled();
    expect(declineDirectorSign).not.toHaveBeenCalled();
  });

  it('shows error state when live session fails to load', async () => {
    const err = new Error('Không có quyền mở phiên ký');
    err.status = 403;
    fetchInternalSigningSession.mockRejectedValue(err);

    renderPage('/ky-dien-tu/sess-forbidden');

    await waitFor(() => expect(screen.getByText('Không có quyền mở phiên ký')).toBeTruthy());
  });
});
