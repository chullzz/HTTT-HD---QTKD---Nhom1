import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import ReceivableReconciliationRequestsPage from '../../src/pages/ReceivableReconciliationRequestsPage';
import useAuthUser from '../../src/hooks/useAuthUser';
import {
  downloadReceivableReconciliationAttachment,
  getReceivableReconciliationDetail,
  listReceivableReconciliations,
  respondReceivableReconciliation,
} from '../../src/services/receivableReconciliationApi';

vi.mock('../../src/hooks/useAuthUser', () => ({ default: vi.fn() }));
vi.mock('../../src/services/feedback', () => ({ showToast: vi.fn() }));
vi.mock('../../src/services/receivableReconciliationApi', () => ({
  listReceivableReconciliations: vi.fn(),
  getReceivableReconciliationDetail: vi.fn(),
  respondReceivableReconciliation: vi.fn(),
  downloadReceivableReconciliationAttachment: vi.fn(),
}));

const sampleItem = {
  id: 'req-1',
  requestCode: 'YC-2026-0001',
  status: 'Submitted',
  customerName: 'Tân Cảng Demo',
  customerCode: 'KH-2026-0001',
  paymentSheetCode: 'TT-2026-0001',
  paymentRecordReference: 'UNC-123',
  content: 'Khách hàng gửi bổ sung chứng từ chuyển khoản.',
  createdAt: '2026-12-20T03:00:00Z',
  attachmentCount: 1,
  exchangeCount: 0,
};

const sampleDetail = {
  ...sampleItem,
  contractCode: 'HD-2026-0001',
  periodName: 'Kỳ 11/2026',
  totalAmount: 40100000,
  paidAmount: 15000000,
  remainingAmount: 25100000,
  dueDate: '2027-01-10T00:00:00Z',
  receivableStatus: 'PartiallyPaid',
  resolutionResult: null,
  attachments: [{ id: 'att-1', fileName: 'unc.pdf', sizeBytes: 1024 }],
  exchanges: [],
};

afterEach(cleanup);

describe('ReceivableReconciliationRequestsPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    useAuthUser.mockReturnValue({
      user: { id: 'u-1', permissions: ['Settlement.View', 'Settlement.Create'] },
    });
    listReceivableReconciliations.mockResolvedValue({ totalCount: 1, items: [sampleItem] });
    getReceivableReconciliationDetail.mockResolvedValue(sampleDetail);
    URL.createObjectURL = vi.fn(() => 'blob:mock-att');
    URL.revokeObjectURL = vi.fn();
  });

  it('lists requests, opens detail, validates resolutionResult, and submits response', async () => {
    respondReceivableReconciliation.mockResolvedValue({
      ...sampleDetail,
      status: 'Resolved',
      resolutionResult: 'Đã đối chiếu khớp sao kê.',
    });

    render(
      <MemoryRouter initialEntries={['/doi-chieu-cong-no']}>
        <ReceivableReconciliationRequestsPage />
      </MemoryRouter>,
    );

    await waitFor(() => expect(screen.getByText('YC-2026-0001')).toBeTruthy());
    fireEvent.click(screen.getByRole('button', { name: /YC-2026-0001/ }));

    await waitFor(() =>
      expect(screen.getByText('Khách hàng gửi bổ sung chứng từ chuyển khoản.', { selector: 'p.whitespace-pre-wrap' })).toBeTruthy(),
    );

    fireEvent.change(screen.getByLabelText('Trạng thái xử lý'), { target: { value: 'Resolved' } });
    fireEvent.click(screen.getByRole('button', { name: /Lưu cập nhật xử lý/ }));

    expect(
      screen.getByText('Vui lòng ghi kết quả xử lý trước khi chuyển trạng thái sang Đã xử lý hoặc Đã đóng.'),
    ).toBeTruthy();
    expect(respondReceivableReconciliation).not.toHaveBeenCalled();

    fireEvent.change(screen.getByPlaceholderText(/Ghi rõ kết quả đối chiếu công nợ/), {
      target: { value: 'Đã đối chiếu khớp sao kê.' },
    });
    fireEvent.click(screen.getByRole('button', { name: /Lưu cập nhật xử lý/ }));

    await waitFor(() => expect(respondReceivableReconciliation).toHaveBeenCalledTimes(1));
    expect(screen.getByText('Đã đối chiếu khớp sao kê.', { selector: 'p' })).toBeTruthy();
  });

  it('downloads customer attachment from detail view', async () => {
    downloadReceivableReconciliationAttachment.mockResolvedValue({ blob: new Blob(['pdf']) });

    render(
      <MemoryRouter initialEntries={['/doi-chieu-cong-no?id=req-1']}>
        <ReceivableReconciliationRequestsPage />
      </MemoryRouter>,
    );

    await waitFor(() => expect(screen.getByRole('button', { name: /unc\.pdf/ })).toBeTruthy());
    fireEvent.click(screen.getByRole('button', { name: /unc\.pdf/ }));

    await waitFor(() =>
      expect(downloadReceivableReconciliationAttachment).toHaveBeenCalledWith('req-1', 'att-1'),
    );
  });

  it('hides response form when user lacks Settlement.Create permission', async () => {
    useAuthUser.mockReturnValue({
      user: { id: 'u-2', permissions: ['Settlement.View'] },
    });

    render(
      <MemoryRouter initialEntries={['/doi-chieu-cong-no?id=req-1']}>
        <ReceivableReconciliationRequestsPage />
      </MemoryRouter>,
    );

    await waitFor(() => expect(screen.getByText('Lịch sử trao đổi (0)')).toBeTruthy());
    expect(screen.queryByRole('button', { name: /Lưu cập nhật xử lý/ })).toBeNull();
  });
});
