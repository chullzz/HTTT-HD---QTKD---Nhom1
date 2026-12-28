import React from 'react';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import CustomerPaymentSheetsPage from '../../src/pages/customer-portal/CustomerPaymentSheetsPage';
import {
  getCustomerContracts,
  getCustomerPaymentSheetDetail,
  getCustomerPaymentSheets,
} from '../../src/services/customerApi';

vi.mock('../../src/services/customerApi', () => ({
  isCustomerAuthenticated: () => true,
  getCustomerAccount: () => ({ id: 'acc-1', contactName: 'Nguyễn Khách Hàng', email: 'portal@demo.vn' }),
  customerLogout: vi.fn(),
  getCustomerContracts: vi.fn(),
  getCustomerPaymentSheets: vi.fn(),
  getCustomerPaymentSheetDetail: vi.fn(),
  downloadCustomerPaymentSheetAttachment: vi.fn(),
}));

function renderPage(initialEntry = '/cong-khach-hang/bang-thanh-toan') {
  return render(
    <MemoryRouter initialEntries={[initialEntry]}>
      <Routes>
        <Route path="/cong-khach-hang/bang-thanh-toan" element={<CustomerPaymentSheetsPage />} />
        <Route path="/cong-khach-hang/bang-thanh-toan/:paymentSheetId" element={<CustomerPaymentSheetsPage />} />
      </Routes>
    </MemoryRouter>
  );
}

afterEach(cleanup);

describe('CustomerPaymentSheetsPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    getCustomerContracts.mockResolvedValue([]);
    getCustomerPaymentSheets.mockResolvedValue({ items: [], totalCount: 0 });
  });

  it('distinguishes cancellation and adjustment badges in list view', async () => {
    getCustomerPaymentSheets.mockResolvedValue({
      totalCount: 2,
      items: [
        {
          id: 'ps-adj',
          code: 'TT-2026-0010',
          contractId: 'c-1',
          contractCode: 'HD-2026-0001',
          periodId: 'p-1',
          periodName: 'Kỳ 10/2026',
          periodStart: '2026-10-01T00:00:00Z',
          periodEnd: '2026-10-31T00:00:00Z',
          isAdjustment: true,
          adjustmentKind: 'Adjustment',
          originalPaymentSheetId: 'ps-orig-1',
          subtotal: 1000000,
          totalTax: 80000,
          grandTotal: 1080000,
          status: 'Approved',
          reconciliationStatus: 'CustomerAgreed',
          approvalStatus: 'Approved',
          esignStatus: null,
          isEffective: true,
        },
        {
          id: 'ps-cancel',
          code: 'TT-2026-0011',
          contractId: 'c-1',
          contractCode: 'HD-2026-0001',
          periodId: 'p-2',
          periodName: 'Kỳ 11/2026',
          periodStart: '2026-11-01T00:00:00Z',
          periodEnd: '2026-11-30T00:00:00Z',
          isAdjustment: true,
          adjustmentKind: 'Cancellation',
          originalPaymentSheetId: 'ps-orig-2',
          subtotal: 0,
          totalTax: 0,
          grandTotal: 0,
          status: 'SigningComplete',
          reconciliationStatus: 'CustomerAgreed',
          approvalStatus: 'SigningComplete',
          esignStatus: 'Signed',
          isEffective: true,
        },
      ],
    });

    renderPage();

    await waitFor(() => expect(screen.getByText('TT-2026-0010')).toBeTruthy());
    expect(screen.getByText('Điều chỉnh')).toBeTruthy();
    expect(screen.getByText('TT-2026-0011')).toBeTruthy();
    expect(screen.getByText('Bảng hủy')).toBeTruthy();
  });

  it('renders cancellation sheet detail with reason, original link, and zero-line copy', async () => {
    getCustomerPaymentSheetDetail.mockResolvedValue({
      id: 'ps-cancel',
      code: 'TT-2026-0011',
      contractId: 'c-1',
      contractCode: 'HD-2026-0001',
      contractName: 'Hợp đồng cảng biển',
      periodId: 'p-2',
      periodName: 'Kỳ 11/2026',
      periodStart: '2026-11-01T00:00:00Z',
      periodEnd: '2026-11-30T00:00:00Z',
      isAdjustment: true,
      adjustmentKind: 'Cancellation',
      adjustmentReason: 'Hủy do lập trùng kỳ sản lượng.',
      originalPaymentSheet: {
        id: 'ps-orig-2',
        code: 'TT-2026-0002',
        status: 'Expired',
        isAdjustment: false,
        adjustmentKind: null,
      },
      adjustmentPaymentSheet: null,
      isEffective: true,
      isReadOnly: true,
      status: 'SigningComplete',
      reconciliationStatus: 'CustomerAgreed',
      approvalStatus: 'SigningComplete',
      esignSessionSummary: {
        sessionId: 'es-1',
        status: 'Signed',
        currentRoundOrder: null,
        currentRoundParty: null,
        currentRoundSignerName: null,
        canCustomerSign: false,
      },
      subtotal: 0,
      totalTax: 0,
      grandTotal: 0,
      lines: [],
      attachments: [],
      allowedActions: ['RequestAdjustment'],
    });

    renderPage('/cong-khach-hang/bang-thanh-toan/ps-cancel');

    await waitFor(() => expect(screen.getByText('Bảng hủy bảng thanh toán')).toBeTruthy());
    expect(screen.getByText(/Hủy cho Bảng thanh toán gốc:/)).toBeTruthy();
    expect(screen.getByText('TT-2026-0002')).toBeTruthy();
    expect(screen.getByText('Hủy do lập trùng kỳ sản lượng.')).toBeTruthy();
    expect(screen.getByText('Bảng hủy không có dòng dịch vụ (tổng tiền bằng 0).')).toBeTruthy();
  });

  it('shows cancellation replacement banner and hides attachments on expired original sheet', async () => {
    getCustomerPaymentSheetDetail.mockResolvedValue({
      id: 'ps-orig-2',
      code: 'TT-2026-0002',
      contractId: 'c-1',
      contractCode: 'HD-2026-0001',
      contractName: 'Hợp đồng cảng biển',
      periodId: 'p-2',
      periodName: 'Kỳ 11/2026',
      periodStart: '2026-11-01T00:00:00Z',
      periodEnd: '2026-11-30T00:00:00Z',
      isAdjustment: false,
      adjustmentKind: null,
      adjustmentReason: null,
      originalPaymentSheet: null,
      adjustmentPaymentSheet: {
        id: 'ps-cancel',
        code: 'TT-2026-0011',
        status: 'SigningComplete',
        isAdjustment: true,
        adjustmentKind: 'Cancellation',
      },
      isEffective: false,
      isReadOnly: true,
      status: 'Expired',
      reconciliationStatus: 'CustomerAgreed',
      approvalStatus: 'Expired',
      esignSessionSummary: null,
      subtotal: 500000,
      totalTax: 40000,
      grandTotal: 540000,
      lines: [],
      attachments: [{ id: 'att-1', fileName: 'old.pdf', contentType: 'application/pdf', sizeBytes: 100 }],
      allowedActions: [],
    });

    renderPage('/cong-khach-hang/bang-thanh-toan/ps-orig-2');

    await waitFor(() => expect(screen.getByText('Mở Bảng hủy TT-2026-0011')).toBeTruthy());
    expect(screen.getByText(/đã bị hủy bởi Bảng hủy mới/)).toBeTruthy();
    expect(screen.queryByText('Tài liệu đính kèm được phép xem')).toBeNull();
  });

  it('shows waiting customer guidance banner and sign/decline button label when applicable', async () => {
    getCustomerPaymentSheetDetail.mockResolvedValue({
      id: 'ps-wait',
      code: 'TT-2026-0020',
      contractId: 'c-1',
      contractCode: 'HD-2026-0001',
      contractName: 'Hợp đồng cảng biển',
      periodId: 'p-3',
      periodName: 'Kỳ 12/2026',
      periodStart: '2026-12-01T00:00:00Z',
      periodEnd: '2026-12-31T00:00:00Z',
      isAdjustment: false,
      adjustmentKind: null,
      adjustmentReason: null,
      originalPaymentSheet: null,
      adjustmentPaymentSheet: null,
      isEffective: true,
      isReadOnly: true,
      status: 'WaitingCustomer',
      reconciliationStatus: 'WaitingCustomer',
      approvalStatus: 'NotSubmitted',
      esignSessionSummary: null,
      subtotal: 1000000,
      totalTax: 80000,
      grandTotal: 1080000,
      lines: [],
      attachments: [],
      allowedActions: [],
    });

    renderPage('/cong-khach-hang/bang-thanh-toan/ps-wait');

    await waitFor(() => expect(screen.getByText('Bảng thanh toán đang chờ Quý khách đối soát')).toBeTruthy());
    expect(screen.getByText(/chọn nút "Xác nhận \/ Phản hồi bảng thanh toán"/)).toBeTruthy();
    expect(screen.queryByText(/liên hệ Bộ phận Kế toán/)).toBeNull();
    expect(
      screen.getByRole('link', { name: /Xác nhận \/ Phản hồi bảng thanh toán/i }).getAttribute('href')
    ).toBe('/cong-khach-hang/ho-so-cho-xu-ly/PaymentSheet/ps-wait');

    cleanup();

    getCustomerPaymentSheetDetail.mockResolvedValue({
      id: 'ps-sign',
      code: 'TT-2026-0021',
      contractId: 'c-1',
      contractCode: 'HD-2026-0001',
      contractName: 'Hợp đồng cảng biển',
      periodId: 'p-3',
      periodName: 'Kỳ 12/2026',
      periodStart: '2026-12-01T00:00:00Z',
      periodEnd: '2026-12-31T00:00:00Z',
      isAdjustment: false,
      adjustmentKind: null,
      adjustmentReason: null,
      originalPaymentSheet: null,
      adjustmentPaymentSheet: null,
      isEffective: true,
      isReadOnly: true,
      status: 'Approved',
      reconciliationStatus: 'CustomerAgreed',
      approvalStatus: 'Approved',
      esignSessionSummary: {
        sessionId: 'es-sign-1',
        status: 'Signing',
        currentRoundOrder: 2,
        currentRoundParty: 'Customer',
        currentRoundSignerName: 'Nguyễn Khách Hàng',
        canCustomerSign: true,
      },
      subtotal: 1000000,
      totalTax: 80000,
      grandTotal: 1080000,
      lines: [],
      attachments: [],
      allowedActions: ['Sign', 'DeclineSign', 'RequestAdjustment'],
    });

    renderPage('/cong-khach-hang/bang-thanh-toan/ps-sign');

    await waitFor(() => expect(screen.getByText('Xem & ký / từ chối ký')).toBeTruthy());
  });

  it('keeps default sign button label when DeclineSign is absent and renders adjustment reason cleanly', async () => {
    getCustomerPaymentSheetDetail.mockResolvedValue({
      id: 'ps-adj-detail',
      code: 'TT-2026-0022',
      contractId: 'c-1',
      contractCode: 'HD-2026-0001',
      contractName: 'Hợp đồng cảng biển',
      periodId: 'p-3',
      periodName: 'Kỳ 12/2026',
      periodStart: '2026-12-01T00:00:00Z',
      periodEnd: '2026-12-31T00:00:00Z',
      isAdjustment: true,
      adjustmentKind: 'Adjustment',
      adjustmentReason: 'Điều chỉnh sản lượng bốc xếp thực tế.',
      originalPaymentSheet: {
        id: 'ps-orig-3',
        code: 'TT-2026-0003',
        status: 'Expired',
        isAdjustment: false,
        adjustmentKind: null,
      },
      adjustmentPaymentSheet: null,
      isEffective: true,
      isReadOnly: true,
      status: 'Approved',
      reconciliationStatus: 'CustomerAgreed',
      approvalStatus: 'Approved',
      esignSessionSummary: {
        sessionId: 'es-sign-2',
        status: 'Signing',
        currentRoundOrder: 2,
        currentRoundParty: 'Customer',
        currentRoundSignerName: 'Nguyễn Khách Hàng',
        canCustomerSign: true,
      },
      subtotal: 1200000,
      totalTax: 96000,
      grandTotal: 1296000,
      lines: [],
      attachments: [],
      allowedActions: ['Sign', 'RequestAdjustment'],
    });

    renderPage('/cong-khach-hang/bang-thanh-toan/ps-adj-detail');

    await waitFor(() => expect(screen.getByText('Ký điện tử bảng thanh toán')).toBeTruthy());
    expect(screen.getByText('Lý do điều chỉnh:')).toBeTruthy();
    expect(screen.getByText('Điều chỉnh sản lượng bốc xếp thực tế.')).toBeTruthy();
    expect(screen.getByText(/rà soát và xử lý theo quy trình/)).toBeTruthy();
  });

  it('hides blank whitespace adjustment reason and keeps back button on 409 error', async () => {
    getCustomerPaymentSheetDetail.mockResolvedValue({
      id: 'ps-adj-blank',
      code: 'TT-2026-0023',
      contractId: 'c-1',
      contractCode: 'HD-2026-0001',
      contractName: 'Hợp đồng cảng biển',
      periodId: 'p-3',
      periodName: 'Kỳ 12/2026',
      periodStart: '2026-12-01T00:00:00Z',
      periodEnd: '2026-12-31T00:00:00Z',
      isAdjustment: true,
      adjustmentKind: 'Cancellation',
      adjustmentReason: '   ',
      originalPaymentSheet: null,
      adjustmentPaymentSheet: null,
      isEffective: true,
      isReadOnly: true,
      status: 'SigningComplete',
      reconciliationStatus: 'CustomerAgreed',
      approvalStatus: 'SigningComplete',
      esignSessionSummary: null,
      subtotal: 0,
      totalTax: 0,
      grandTotal: 0,
      lines: [],
      attachments: [],
      allowedActions: [],
    });

    renderPage('/cong-khach-hang/bang-thanh-toan/ps-adj-blank');

    await waitFor(() => expect(screen.getByText('Bảng hủy bảng thanh toán')).toBeTruthy());
    expect(screen.queryByText('Lý do hủy:')).toBeNull();

    cleanup();

    const conflictError = new Error('Bảng thanh toán đang được cập nhật hoặc đã thu hồi.');
    conflictError.status = 409;
    getCustomerPaymentSheetDetail.mockRejectedValue(conflictError);

    renderPage('/cong-khach-hang/bang-thanh-toan/ps-revoked');

    await waitFor(() =>
      expect(screen.getByText('Bảng thanh toán đang được cập nhật hoặc đã thu hồi.')).toBeTruthy()
    );
    expect(screen.getByRole('button', { name: /Quay lại danh sách bảng thanh toán/i })).toBeTruthy();
    expect(
      screen.queryByText('Không tìm thấy bảng thanh toán phù hợp hoặc bản này không khả dụng.')
    ).toBeNull();
  });
});
