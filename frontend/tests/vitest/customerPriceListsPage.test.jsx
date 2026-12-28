import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import CustomerPriceListsPage from '../../src/pages/customer-portal/CustomerPriceListsPage';
import {
  getCustomerPriceListDetail,
  getCustomerPriceLists,
  getCustomerPriceListVersions,
  isCustomerAuthenticated,
} from '../../src/services/customerApi';

vi.mock('../../src/services/customerApi', () => ({
  isCustomerAuthenticated: vi.fn(),
  getCustomerAccount: () => ({ id: 'acc-1', contactName: 'Khách hàng Bảng giá', email: 'portal@demo.vn' }),
  customerLogout: vi.fn(),
  getCustomerPriceLists: vi.fn(),
  getCustomerPriceListDetail: vi.fn(),
  getCustomerPriceListVersions: vi.fn(),
}));

function renderPage(initialEntry = '/cong-khach-hang/bang-gia') {
  return render(
    <MemoryRouter initialEntries={[initialEntry]}>
      <Routes>
        <Route path="/cong-khach-hang/dang-nhap" element={<div>Trang đăng nhập KH</div>} />
        <Route path="/cong-khach-hang/bang-gia" element={<CustomerPriceListsPage />} />
        <Route path="/cong-khach-hang/bang-gia/:priceListId" element={<CustomerPriceListsPage />} />
      </Routes>
    </MemoryRouter>,
  );
}

const samplePriceLists = [
  {
    id: 'pl-2',
    code: 'BG-2026-0002',
    versionNumber: 2,
    status: 'Active',
    isCurrent: true,
    hasHistory: true,
    contractId: 'c-1',
    contractCode: 'HD-2026-0001',
    contractName: 'Hợp đồng cảng biển',
    serviceGroupId: 'g-1',
    serviceGroupName: 'Bốc xếp',
    effectiveFrom: '2026-07-01T00:00:00Z',
    effectiveTo: '2026-12-31T00:00:00Z',
    lines: [
      {
        serviceId: 's-1',
        serviceCode: 'DV-BX-01',
        serviceName: 'Bốc xếp container 20ft',
        serviceGroupId: 'g-1',
        serviceGroupName: 'Bốc xếp',
        unit: 'Container',
        unitPrice: '1500000.00',
        note: 'Giá mới',
      },
    ],
  },
  {
    id: 'pl-1',
    code: 'BG-2026-0001',
    versionNumber: 1,
    status: 'Superseded',
    isCurrent: false,
    hasHistory: true,
    contractId: 'c-1',
    contractCode: 'HD-2026-0001',
    contractName: 'Hợp đồng cảng biển',
    serviceGroupId: 'g-1',
    serviceGroupName: 'Bốc xếp',
    effectiveFrom: '2026-01-01T00:00:00Z',
    effectiveTo: '2026-06-30T00:00:00Z',
    lines: [],
  },
];

afterEach(cleanup);

describe('CustomerPriceListsPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    isCustomerAuthenticated.mockReturnValue(true);
    getCustomerPriceLists.mockResolvedValue([]);
  });

  it('redirects unauthenticated customer to login with redirect query', () => {
    isCustomerAuthenticated.mockReturnValue(false);
    renderPage();
    expect(screen.getByText('Trang đăng nhập KH')).toBeTruthy();
  });

  it('renders active and historical price lists and switches filter tabs', async () => {
    getCustomerPriceLists.mockResolvedValue(samplePriceLists);

    renderPage();

    await waitFor(() => expect(screen.getByText('BG-2026-0002')).toBeTruthy());
    expect(screen.getByText('BG-2026-0001')).toBeTruthy();
    expect(screen.getByText('Bốc xếp container 20ft')).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: /Lịch sử phiên bản cũ \(1\)/ }));
    expect(screen.queryByText('BG-2026-0002')).toBeNull();
    expect(screen.getByText('BG-2026-0001')).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: /Đang áp dụng \(1\)/ }));
    expect(screen.getByText('BG-2026-0002')).toBeTruthy();
    expect(screen.queryByText('BG-2026-0001')).toBeNull();

    fireEvent.change(screen.getByPlaceholderText('Nhập mã BG, mã hoặc tên dịch vụ...'), {
      target: { value: 'không-tồn-tại' },
    });
    expect(screen.getByText('Không tìm thấy bảng giá phù hợp với bộ lọc')).toBeTruthy();
  });

  it('shows not-linked banner when account is unlinked', async () => {
    const err = new Error('Chưa liên kết');
    err.payload = { code: 'customer_portal.not_linked' };
    getCustomerPriceLists.mockRejectedValue(err);

    renderPage();

    await waitFor(() =>
      expect(screen.getByText('Tài khoản chưa liên kết với Hồ sơ Khách hàng')).toBeTruthy(),
    );
  });

  it('renders detail view with previous price column and version history', async () => {
    getCustomerPriceListDetail.mockResolvedValue({
      id: 'pl-2',
      code: 'BG-2026-0002',
      versionNumber: 2,
      status: 'Active',
      isCurrent: true,
      contractCode: 'HD-2026-0001',
      contractName: 'Hợp đồng cảng biển',
      serviceGroupName: 'Bốc xếp',
      previousVersionId: 'pl-1',
      previousVersionCode: 'BG-2026-0001',
      previousVersionNumber: 1,
      effectiveFrom: '2026-07-01T00:00:00Z',
      effectiveTo: '2026-12-31T00:00:00Z',
      lines: [
        {
          serviceId: 's-1',
          serviceCode: 'DV-BX-01',
          serviceName: 'Bốc xếp container 20ft',
          unit: 'Container',
          unitPrice: '1500000.00',
          previousUnitPrice: '1250000.00',
          note: null,
        },
      ],
    });
    getCustomerPriceListVersions.mockResolvedValue({
      hasHistory: true,
      versions: [
        {
          id: 'pl-2',
          code: 'BG-2026-0002',
          versionNumber: 2,
          status: 'Active',
          effectiveFrom: '2026-07-01T00:00:00Z',
          effectiveTo: '2026-12-31T00:00:00Z',
          lineCount: 1,
        },
        {
          id: 'pl-1',
          code: 'BG-2026-0001',
          versionNumber: 1,
          status: 'Superseded',
          effectiveFrom: '2026-01-01T00:00:00Z',
          effectiveTo: '2026-06-30T00:00:00Z',
          lineCount: 1,
        },
      ],
    });

    renderPage('/cong-khach-hang/bang-gia/pl-2');

    await waitFor(() => expect(screen.getByText('Đơn giá phiên bản trước')).toBeTruthy());
    expect(screen.getByText(/BG-2026-0001 \(v1\)/)).toBeTruthy();
    expect(screen.getByText('Lịch sử phiên bản')).toBeTruthy();
  });

  it('shows not-found message when detail API returns 404', async () => {
    const err = new Error('Not found');
    err.status = 404;
    err.payload = { code: 'customer_portal.price_list_not_found' };
    getCustomerPriceListDetail.mockRejectedValue(err);
    getCustomerPriceListVersions.mockRejectedValue(err);

    renderPage('/cong-khach-hang/bang-gia/missing');

    await waitFor(() =>
      expect(screen.getByText('Phiên bản bảng giá không tồn tại hoặc bạn không có quyền xem')).toBeTruthy(),
    );
  });
});
