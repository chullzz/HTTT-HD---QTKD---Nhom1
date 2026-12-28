import React from 'react';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import CustomerSigningPage from '../../src/pages/customer-portal/CustomerSigningPage';
import { isCustomerAuthenticated } from '../../src/services/customerApi';
import {
  DEMO_SIGNING_SCENARIOS,
  fetchCustomerSigningPdfBlobUrl,
  fetchCustomerSigningSession,
} from '../../src/services/signingApi';

vi.mock('../../src/services/feedback', () => ({ showToast: vi.fn() }));
vi.mock('../../src/services/customerApi', () => ({
  isCustomerAuthenticated: vi.fn(),
  getCustomerAccount: () => ({ id: 'acc-1', contactName: 'Khách ký', email: 'khoi.tran@tancang.vn' }),
  customerLogout: vi.fn(),
}));
vi.mock('../../src/services/signingApi', async () => {
  const actual = await vi.importActual('../../src/services/signingApi');
  return {
    ...actual,
    fetchCustomerSigningSession: vi.fn(),
    fetchCustomerSigningPdfBlobUrl: vi.fn(),
  };
});

function renderPage(initialEntry) {
  return render(
    <MemoryRouter initialEntries={[initialEntry]}>
      <Routes>
        <Route path="/cong-khach-hang/ky-dien-tu/xem-truoc" element={<CustomerSigningPage previewMode />} />
        <Route path="/cong-khach-hang/ky-dien-tu/:sessionId" element={<CustomerSigningPage />} />
        <Route path="/cong-khach-hang/dang-nhap" element={<div>Trang đăng nhập KH</div>} />
      </Routes>
    </MemoryRouter>,
  );
}

afterEach(() => {
  cleanup();
  sessionStorage.clear();
});

describe('CustomerSigningPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    isCustomerAuthenticated.mockReturnValue(true);
    URL.createObjectURL = vi.fn(() => 'blob:mock-customer-pdf');
    URL.revokeObjectURL = vi.fn();
    fetchCustomerSigningPdfBlobUrl.mockResolvedValue('blob:live-customer-pdf');
  });

  it('requires login when unauthenticated and no link token is provided', () => {
    isCustomerAuthenticated.mockReturnValue(false);
    renderPage('/cong-khach-hang/ky-dien-tu/sess-1');
    expect(screen.getByRole('button', { name: /Đăng nhập Cổng khách hàng/ })).toBeTruthy();
    expect(fetchCustomerSigningSession).not.toHaveBeenCalled();
  });

  it('persists link token from query into sessionStorage and loads session', async () => {
    isCustomerAuthenticated.mockReturnValue(false);
    fetchCustomerSigningSession.mockResolvedValue({
      ...DEMO_SIGNING_SCENARIOS[1].session,
      id: 'sess-link',
    });

    renderPage('/cong-khach-hang/ky-dien-tu/sess-link?token=secret-link-token');

    await waitFor(() =>
      expect(fetchCustomerSigningSession).toHaveBeenCalledWith(
        'sess-link',
        expect.objectContaining({ linkToken: 'secret-link-token' }),
      ),
    );
    expect(sessionStorage.getItem('qtkd.signingLinkToken.sess-link')).toBe('secret-link-token');
  });

  it('clears invalid link token when API rejects with 401', async () => {
    isCustomerAuthenticated.mockReturnValue(false);
    const err = new Error('Liên kết ký đã hết hạn');
    err.status = 401;
    fetchCustomerSigningSession.mockRejectedValue(err);

    renderPage('/cong-khach-hang/ky-dien-tu/sess-expired?token=bad-token');

    await waitFor(() => expect(screen.getByText('Liên kết ký không hợp lệ hoặc đã hết hiệu lực')).toBeTruthy());
    expect(sessionStorage.getItem('qtkd.signingLinkToken.sess-expired')).toBeNull();
  });

  it('renders customer preview mode with demo scenario', async () => {
    renderPage('/cong-khach-hang/ky-dien-tu/xem-truoc');

    await waitFor(() => expect(screen.getAllByText(/HD-2026-0005/).length).toBeGreaterThan(0));
    expect(screen.getByText(/Chế độ xem trước/)).toBeTruthy();
  });
});
