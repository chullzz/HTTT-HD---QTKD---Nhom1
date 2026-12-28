import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import CustomerProductionVolumesPage from '../../src/pages/customer-portal/CustomerProductionVolumesPage';
import {
  downloadCustomerProductionStatement,
  downloadCustomerProductionVolumeAttachment,
  getCustomerProductionPeriodDetail,
  getCustomerProductionPeriods,
  isCustomerAuthenticated,
} from '../../src/services/customerApi';

vi.mock('../../src/services/customerApi', () => ({
  isCustomerAuthenticated: vi.fn(),
  getCustomerAccount: () => ({ id: 'acc-1', contactName: 'Khách hàng E2E', email: 'portal@demo.vn' }),
  customerLogout: vi.fn(),
  getCustomerProductionPeriods: vi.fn(),
  getCustomerProductionPeriodDetail: vi.fn(),
  downloadCustomerProductionVolumeAttachment: vi.fn(),
  downloadCustomerProductionStatement: vi.fn(),
}));

function renderPage(initialEntry = '/cong-khach-hang/san-luong') {
  return render(
    <MemoryRouter initialEntries={[initialEntry]}>
      <Routes>
        <Route path="/cong-khach-hang/dang-nhap" element={<div>Trang đăng nhập KH</div>} />
        <Route path="/cong-khach-hang/san-luong" element={<CustomerProductionVolumesPage />} />
        <Route path="/cong-khach-hang/san-luong/:periodId" element={<CustomerProductionVolumesPage />} />
      </Routes>
    </MemoryRouter>,
  );
}

afterEach(cleanup);

describe('CustomerProductionVolumesPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    isCustomerAuthenticated.mockReturnValue(true);
    getCustomerProductionPeriods.mockResolvedValue({
      items: [],
      totalCount: 0,
      filterOptions: { contracts: [], services: [] },
    });
    URL.createObjectURL = vi.fn(() => 'blob:mock-url');
    URL.revokeObjectURL = vi.fn();
  });

  it('redirects unauthenticated customer to login page', () => {
    isCustomerAuthenticated.mockReturnValue(false);
    renderPage();
    expect(screen.getByText('Trang đăng nhập KH')).toBeTruthy();
  });

  it('renders list view with periods and updates query when filtering by status', async () => {
    getCustomerProductionPeriods.mockResolvedValue({
      totalCount: 1,
      filterOptions: {
        contracts: [{ id: 'c-1', code: 'HD-2026-0001', name: 'Hợp đồng cảng biển' }],
        services: [{ id: 's-1', code: 'DV-BX-01', name: 'Bốc xếp container 20ft' }],
      },
      items: [
        {
          periodId: 'p-1',
          periodName: 'Kỳ 11/2026',
          periodStart: '2026-11-01T00:00:00Z',
          periodEnd: '2026-11-30T00:00:00Z',
          contractCode: 'HD-2026-0001',
          contractName: 'Hợp đồng cảng biển',
          reconciliationStatus: 'PendingCustomerReconciliation',
          reconciliationDueAt: '2026-12-05T00:00:00Z',
          isLocked: false,
          serviceSummaries: [
            { serviceId: 's-1', serviceName: 'Bốc xếp container 20ft', unit: 'Container', totalQuantity: 24 },
          ],
        },
      ],
    });

    renderPage();

    await waitFor(() => expect(screen.getByText('Kỳ 11/2026')).toBeTruthy());
    expect(screen.getByText('HD-2026-0001')).toBeTruthy();
    expect(screen.getByText('Chưa khóa')).toBeTruthy();

    fireEvent.change(screen.getByLabelText('Trạng thái đối soát'), { target: { value: 'Agreed' } });

    await waitFor(() =>
      expect(getCustomerProductionPeriods).toHaveBeenCalledWith(
        expect.objectContaining({ reconciliationStatus: 'Agreed' }),
      ),
    );
  });

  it('shows not-linked warning when account is not linked to a customer', async () => {
    const err = new Error('Chưa liên kết');
    err.payload = { code: 'customer_portal.not_linked' };
    getCustomerProductionPeriods.mockRejectedValue(err);

    renderPage();

    await waitFor(() =>
      expect(screen.getByText('Tài khoản chưa liên kết với Hồ sơ Khách hàng')).toBeTruthy(),
    );
  });

  it('renders detail view with summary, volume rows, confirm link, and downloads', async () => {
    getCustomerProductionPeriodDetail.mockResolvedValue({
      period: {
        id: 'p-1',
        periodId: 'p-1',
        periodName: 'Kỳ 11/2026',
        periodStart: '2026-11-01T00:00:00Z',
        periodEnd: '2026-11-30T00:00:00Z',
        contractCode: 'HD-2026-0001',
        contractName: 'Hợp đồng cảng biển',
        reconciliationStatus: 'PendingCustomerReconciliation',
        reconciliationDueAt: '2026-12-05T00:00:00Z',
        statementVersion: 2,
        statementDownloadable: true,
        isLocked: false,
        statementAttachments: [
          { id: 'st-1', fileName: 'ban-ke-v2.pdf', contentType: 'application/pdf' },
        ],
      },
      availableServices: [{ id: 's-1', code: 'DV-BX-01', name: 'Bốc xếp container 20ft' }],
      summaryByService: [
        {
          serviceId: 's-1',
          serviceCode: 'DV-BX-01',
          serviceName: 'Bốc xếp container 20ft',
          unit: 'Container',
          entryCount: 1,
          totalQuantity: 24,
        },
      ],
      volumes: [
        {
          id: 'v-1',
          occurrenceDate: '2026-11-10T00:00:00Z',
          serviceCode: 'DV-BX-01',
          serviceName: 'Bốc xếp container 20ft',
          quantity: 24,
          unit: 'Container',
          documentNumber: 'PXK-001',
          documentDate: '2026-11-10T00:00:00Z',
          attachments: [{ id: 'a-1', fileName: 'phieu-xuat-kho.pdf', contentType: 'application/pdf' }],
        },
      ],
    });
    downloadCustomerProductionStatement.mockResolvedValue({ blob: new Blob(['pdf']) });
    downloadCustomerProductionVolumeAttachment.mockResolvedValue({ blob: new Blob(['att']) });

    renderPage('/cong-khach-hang/san-luong/p-1');

    await waitFor(() => expect(screen.getByText('Bản kê v2')).toBeTruthy());
    expect(screen.getByText('PXK-001')).toBeTruthy();
    expect(screen.getByRole('link', { name: /Xác nhận \/ Phản hồi bản kê/ })).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: /Tải bản kê PDF/ }));
    await waitFor(() =>
      expect(downloadCustomerProductionStatement).toHaveBeenCalledWith('p-1', { format: 'pdf' }),
    );

    fireEvent.click(screen.getByRole('button', { name: /phieu-xuat-kho\.pdf/ }));
    await waitFor(() =>
      expect(downloadCustomerProductionVolumeAttachment).toHaveBeenCalledWith('p-1', 'v-1', 'a-1'),
    );
  });

  it('shows error state and retries when loading list fails', async () => {
    getCustomerProductionPeriods
      .mockRejectedValueOnce(new Error('Mất kết nối máy chủ'))
      .mockResolvedValueOnce({ items: [], totalCount: 0, filterOptions: { contracts: [], services: [] } });

    renderPage();

    await waitFor(() => expect(screen.getByText('Không tải được danh sách kỳ sản lượng')).toBeTruthy());
    fireEvent.click(screen.getByRole('button', { name: /Thử lại/ }));

    await waitFor(() => expect(getCustomerProductionPeriods).toHaveBeenCalledTimes(2));
    expect(screen.getByText('Không có dữ liệu sản lượng cho lựa chọn hiện tại.')).toBeTruthy();
  });
});
