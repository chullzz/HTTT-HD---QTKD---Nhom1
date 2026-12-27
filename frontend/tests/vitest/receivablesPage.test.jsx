import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import ReceivableDetailPage from '../../src/pages/ReceivableDetailPage';
import ReceivablesPage from '../../src/pages/ReceivablesPage';
import { getCurrentUser } from '../../src/services/api';
import { dismissToast, getFeedback } from '../../src/services/feedback';
import { getReceivable, listReceivables } from '../../src/services/receivableApi';
import { downloadReceivablePaymentAttachment, recordReceivablePayment } from '../../src/services/receivablePaymentApi';

vi.mock('../../src/services/receivableApi');
vi.mock('../../src/services/receivablePaymentApi');
vi.mock('../../src/services/api', async (importOriginal) => ({ ...(await importOriginal()), getCurrentUser: vi.fn() }));

const customerOptions = [
  { id: 'c1', code: 'KH-1', name: 'Công ty Tân Cảng' },
  { id: 'c2', code: 'KH-2', name: 'Công ty Hải An' },
];
const overdue = {
  id: 'r1', customerId: 'c1', customerCode: 'KH-1', customerName: 'Công ty Tân Cảng',
  paymentSheetId: 's1', paymentSheetCode: 'TT-2026-0001',
  totalAmount: 1500000, paidAmount: 500000, remainingAmount: 1000000, dueDate: '2026-12-20', status: 'Overdue',
};
const list = {
  totals: { totalAmount: 1500000, paidAmount: 500000, remainingAmount: 1000000, overdueAmount: 1000000 },
  customers: [{
    customerId: 'c1', customerCode: 'KH-1', customerName: 'Công ty Tân Cảng',
    totalAmount: 1500000, paidAmount: 500000, remainingAmount: 1000000, overdueAmount: 1000000, nearestDueDate: '2026-12-20',
  }],
  items: [overdue],
  customerOptions,
};
const none = { totals: { totalAmount: 0, paidAmount: 0, remainingAmount: 0, overdueAmount: 0 }, customers: [], items: [], customerOptions };
const detail = {
  ...overdue, periodName: 'Kỳ 11/2026', contractCode: 'HD-2026-0001', contractName: 'Hợp đồng lưu kho', payments: [],
};

function Here() {
  const { pathname, search } = useLocation();
  return <output>{pathname + search}</output>;
}

const open = (path) => render(
  <MemoryRouter initialEntries={[path]}>
    <Routes>
      <Route path="/cong-no" element={<ReceivablesPage />} />
      <Route path="/cong-no/:receivableId" element={<ReceivableDetailPage />} />
    </Routes>
    <Here />
  </MemoryRouter>,
);
const here = () => screen.getByRole('status').textContent;
const filterButton = () => screen.getByRole('button', { name: 'Lọc' });

beforeEach(() => {
  vi.resetAllMocks();
  listReceivables.mockResolvedValue(list);
  getReceivable.mockResolvedValue(detail);
  getCurrentUser.mockReturnValue({ id: 'u1', permissions: ['Settlement.View', 'Settlement.Create'] });
  dismissToast();
});
afterEach(cleanup);

describe('ReceivablesPage', () => {
  it('shows totals, customer summary and receivables', async () => {
    open('/cong-no');
    const items = within(await screen.findByRole('table', { name: 'Các khoản Công nợ' }));
    const row = items.getByRole('row', { name: /TT-2026-0001/ });
    expect([...row.cells].map((cell) => cell.textContent)).toEqual([
      'TT-2026-0001', 'Công ty Tân CảngKH-1', '1.500.000', '500.000', '1.000.000', '20/12/2026', 'Quá hạn',
    ]);

    const customer = within(screen.getByRole('table', { name: 'Tổng hợp theo Khách hàng' })).getByRole('row', { name: /Tân Cảng/ });
    expect([...customer.cells].map((cell) => cell.textContent)).toEqual([
      'Công ty Tân CảngKH-1', '1.500.000', '500.000', '1.000.000', '1.000.000', '20/12/2026',
    ]);
    const totals = screen.getByRole('group', { name: 'Tổng theo bộ lọc' });
    expect(totals.textContent).toBe('Số phải thu1.500.000 VNDĐã thu500.000 VNDCòn nợ1.000.000 VNDQuá hạn1.000.000 VND');
  });

  it('writes the filter to the URL and clears it', async () => {
    open('/cong-no');
    await screen.findByRole('link', { name: 'TT-2026-0001' });
    fireEvent.change(screen.getByLabelText('Khách hàng'), { target: { value: 'c1' } });
    fireEvent.change(screen.getByLabelText('Trạng thái'), { target: { value: 'Overdue' } });
    fireEvent.change(screen.getByLabelText('Hạn từ ngày'), { target: { value: '01/12/2026' } });
    fireEvent.change(screen.getByLabelText('Hạn đến ngày'), { target: { value: '31/12/2026' } });
    fireEvent.click(filterButton());

    await screen.findByRole('link', { name: 'TT-2026-0001' });
    expect(here()).toBe('/cong-no?customerId=c1&status=Overdue&dueFrom=2026-12-01&dueTo=2026-12-31');
    expect(listReceivables).toHaveBeenLastCalledWith({ customerId: 'c1', status: 'Overdue', dueFrom: '2026-12-01', dueTo: '2026-12-31' });

    fireEvent.click(screen.getByRole('button', { name: 'Xóa bộ lọc' }));
    await screen.findByRole('link', { name: 'TT-2026-0001' });
    expect(here()).toBe('/cong-no');
    expect(screen.getByLabelText('Hạn từ ngày').value).toBe('');
  });

  it('restores the filter form from the URL', async () => {
    open('/cong-no?customerId=c1&status=Overdue&dueFrom=2026-12-01');
    await screen.findByRole('link', { name: 'TT-2026-0001' });
    expect(['Khách hàng', 'Trạng thái', 'Hạn từ ngày', 'Hạn đến ngày'].map((label) => screen.getByLabelText(label).value))
      .toEqual(['c1', 'Overdue', '01/12/2026', '']);
  });

  it.each([
    ['31/12/2026', '01/12/2026', 'Từ ngày phải trước hoặc bằng Đến ngày.'],
    ['31/02/2026', '', 'Ngày không đúng định dạng DD/MM/YYYY.'],
  ])('reports an invalid range %s - %s without calling the API', async (from, to, message) => {
    open('/cong-no');
    await screen.findByRole('link', { name: 'TT-2026-0001' });
    fireEvent.change(screen.getByLabelText('Hạn từ ngày'), { target: { value: from } });
    fireEvent.change(screen.getByLabelText('Hạn đến ngày'), { target: { value: to } });
    fireEvent.click(filterButton());

    expect(screen.getByText(message)).toBeTruthy();
    expect(screen.getByLabelText('Hạn từ ngày').value).toBe(from);
    expect(listReceivables).toHaveBeenCalledTimes(1);
  });

  it('shows server validation errors on the filter field', async () => {
    listReceivables.mockRejectedValue(Object.assign(new Error('Bộ lọc Công nợ chưa hợp lệ.'), { errors: { dueFrom: 'Từ ngày không đúng định dạng ngày.' } }));
    open('/cong-no?dueFrom=abc');
    expect(await screen.findByText('Từ ngày không đúng định dạng ngày.')).toBeTruthy();
    expect(screen.queryByRole('table')).toBeNull();
    expect(screen.queryByRole('button', { name: 'Thử lại' })).toBeNull();
  });

  it('keeps an impossible date from the URL visible next to its error', async () => {
    listReceivables.mockRejectedValue(Object.assign(new Error('Bộ lọc Công nợ chưa hợp lệ.'), { errors: { dueFrom: 'Từ ngày không đúng định dạng ngày.' } }));
    open('/cong-no?dueFrom=2026-02-31');
    expect(await screen.findByText('Từ ngày không đúng định dạng ngày.')).toBeTruthy();
    expect(screen.getByLabelText('Hạn từ ngày').value).toBe('2026-02-31');
  });

  it('keeps the retry button while the filter form is edited after a loading error', async () => {
    listReceivables.mockRejectedValueOnce(new Error('Lỗi.'));
    open('/cong-no');
    await screen.findByRole('alert');
    fireEvent.change(screen.getByLabelText('Trạng thái'), { target: { value: 'Overdue' } });
    fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }));
    expect(await screen.findByRole('link', { name: 'TT-2026-0001' })).toBeTruthy();
  });

  it('loads again when the same filter is submitted', async () => {
    listReceivables.mockRejectedValueOnce(new Error('Lỗi.'));
    open('/cong-no?customerId=c1');
    await screen.findByRole('alert');
    fireEvent.click(filterButton());
    expect(await screen.findByRole('link', { name: 'TT-2026-0001' })).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
    expect(listReceivables).toHaveBeenCalledTimes(2);
  });

  it('keeps the server field error when the same invalid filter is submitted', async () => {
    const message = 'Trạng thái Công nợ không hợp lệ.';
    listReceivables.mockRejectedValue(Object.assign(new Error('Lỗi.'), { errors: { status: message } }));
    open('/cong-no?status=Paid');
    await screen.findByText(message);
    fireEvent.click(filterButton());
    await waitFor(() => expect(listReceivables).toHaveBeenCalledTimes(2));
    expect(await screen.findByText(message)).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Thử lại' })).toBeNull();
  });

  it('replaces a loading error with the filter error until the dates are fixed', async () => {
    listReceivables.mockRejectedValueOnce(new Error('Lỗi.'));
    open('/cong-no');
    await screen.findByRole('alert');
    fireEvent.change(screen.getByLabelText('Hạn từ ngày'), { target: { value: '31/02/2026' } });
    fireEvent.click(filterButton());
    expect(screen.getByRole('alert').textContent).toContain('Bộ lọc chưa hợp lệ');
    expect(screen.queryByRole('button', { name: 'Thử lại' })).toBeNull();

    fireEvent.change(screen.getByLabelText('Hạn từ ngày'), { target: { value: '' } });
    expect(screen.queryByRole('button', { name: 'Thử lại' })).toBeNull();
    fireEvent.click(filterButton());
    expect(await screen.findByRole('link', { name: 'TT-2026-0001' })).toBeTruthy();
  });

  it('keeps the customer options when a later filter fails', async () => {
    open('/cong-no?customerId=c1');
    fireEvent.click(await screen.findByRole('button', { name: 'Xóa bộ lọc' }));
    await screen.findByRole('link', { name: 'TT-2026-0001' });
    listReceivables.mockRejectedValue(new Error('Lỗi.'));
    fireEvent.change(screen.getByLabelText('Khách hàng'), { target: { value: 'c2' } });
    fireEvent.click(filterButton());
    await screen.findByRole('alert');
    expect(screen.queryByRole('table')).toBeNull();
    expect(screen.getByRole('option', { name: 'KH-2 · Công ty Hải An' }).selected).toBe(true);
  });

  it('retries after a loading error', async () => {
    listReceivables.mockRejectedValueOnce(new Error('GET /api/v1/receivables thất bại (500)'));
    open('/cong-no');
    expect(await screen.findByText('Không tải được danh sách công nợ')).toBeTruthy();
    expect(screen.queryByText(/api/)).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }));
    expect(await screen.findByRole('link', { name: 'TT-2026-0001' })).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('filters by a customer from the summary and keeps the other filters', async () => {
    open('/cong-no?status=Overdue');
    fireEvent.click(await screen.findByRole('button', { name: 'Công ty Tân Cảng' }));
    await screen.findByRole('link', { name: 'TT-2026-0001' });
    expect(here()).toBe('/cong-no?customerId=c1&status=Overdue');
  });

  it('tells no receivables apart from no match', async () => {
    listReceivables.mockResolvedValue({ ...none, customerOptions: [] });
    open('/cong-no');
    expect(await screen.findByText('Chưa có công nợ')).toBeTruthy();
    cleanup();

    listReceivables.mockResolvedValue(none);
    open('/cong-no?status=Settled');
    expect(await screen.findByText('Không có khoản phù hợp')).toBeTruthy();
    expect(screen.queryByText('Chưa có công nợ')).toBeNull();
  });
});

describe('ReceivableDetailPage', () => {
  it('opens from the list and goes back with the same filter', async () => {
    open('/cong-no?customerId=c1');
    fireEvent.click(await screen.findByRole('link', { name: 'TT-2026-0001' }));
    expect(await screen.findByText('Chưa có lần thanh toán nào')).toBeTruthy();
    expect(getReceivable).toHaveBeenCalledWith('r1');
    expect(screen.getByRole('link', { name: 'Mở Bảng thanh toán TT-2026-0001' }).getAttribute('href')).toBe('/bang-thanh-toan/s1');
    expect(screen.getByText('Quá hạn')).toBeTruthy();

    fireEvent.click(screen.getByRole('link', { name: 'Quay lại danh sách công nợ' }));
    await screen.findByRole('table', { name: 'Các khoản Công nợ' });
    expect(here()).toBe('/cong-no?customerId=c1');
  });

  it('shows full and partial payment records', async () => {
    getReceivable.mockResolvedValue({
      ...detail,
      payments: [
        { paidOn: '2026-12-10', amount: 200000, method: 'Cash', documentNumber: 'PT-02', note: null, attachments: [{ id: 'f1', fileName: 'phieu-thu.pdf' }], recordedByName: 'Kế toán A', recordedAt: '2026-12-10T18:00:00Z' },
        { paidOn: '2026-12-01', amount: 300000, method: 'BankTransfer', documentNumber: null, note: 'UNC-01', attachments: [], recordedByName: null, recordedAt: null },
      ],
    });
    open('/cong-no/r1');
    const rows = within(await screen.findByRole('table', { name: 'Lịch sử thanh toán' })).getAllByRole('row').slice(1);
    expect(rows.map((row) => [...row.cells].map((cell) => cell.textContent))).toEqual([
      ['10/12/2026', '200.000', 'Tiền mặt', 'PT-02phieu-thu.pdf', '—', 'Kế toán A01:00 11/12/2026'],
      ['01/12/2026', '300.000', 'Chuyển khoản', '—', 'UNC-01', '—'],
    ]);
  });

  it.each([
    [404, 'Không tìm thấy khoản Công nợ', false],
    [500, 'Không tải được khoản Công nợ', true],
  ])('reports a receivable that cannot be loaded (%i)', async (status, message, canRetry) => {
    getReceivable.mockRejectedValueOnce(Object.assign(new Error(`GET /api/v1/receivables/x thất bại (${status})`), { status }));
    open('/cong-no/x');
    expect(await screen.findByText(message)).toBeTruthy();
    expect(screen.queryByText(/api/)).toBeNull();
    expect(screen.getByRole('link', { name: 'Quay lại danh sách công nợ' })).toBeTruthy();

    const retry = screen.queryByRole('button', { name: 'Thử lại' });
    expect(Boolean(retry)).toBe(canRetry);
    if (!canRetry) return;
    fireEvent.click(retry);
    expect(await screen.findByText('Chưa có lần thanh toán nào')).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('shows two attachments with the same file name', async () => {
    const consoleError = vi.spyOn(console, 'error').mockImplementation(() => {});
    getReceivable.mockResolvedValue({
      ...detail,
      payments: [{ paidOn: '2026-12-10', amount: 1, method: 'Cash', documentNumber: null, note: null, attachments: [{ id: 'f1', fileName: 'unc.pdf' }, { id: 'f2', fileName: 'unc.pdf' }], recordedByName: null, recordedAt: null }],
    });
    open('/cong-no/r1');
    expect(await screen.findAllByText('unc.pdf')).toHaveLength(2);
    expect(consoleError).not.toHaveBeenCalled();
    consoleError.mockRestore();
  });

  it('downloads a payment document and reports a failed download', async () => {
    const file = { id: 'f1', fileName: 'unc.pdf' };
    getReceivable.mockResolvedValue({
      ...detail,
      payments: [{ paidOn: '2026-12-10', amount: 1, method: 'Cash', documentNumber: 'PT-01', note: null, attachments: [file], recordedByName: null, recordedAt: null }],
    });
    downloadReceivablePaymentAttachment.mockRejectedValue(new Error('Không tìm thấy tệp chứng từ.'));
    open('/cong-no/r1');
    fireEvent.click(await screen.findByRole('button', { name: 'Tải tệp unc.pdf' }));
    expect(downloadReceivablePaymentAttachment).toHaveBeenCalledWith('r1', file);
    await waitFor(() => expect(getFeedback().toast).toMatchObject({ type: 'error', message: 'Không tìm thấy tệp chứng từ.' }));
  });

  describe('recording a payment', () => {
    const recordButton = () => screen.queryByRole('button', { name: 'Ghi nhận thanh toán' });
    const fillAndSave = async () => {
      await screen.findByText('Chưa có lần thanh toán nào');
      fireEvent.click(recordButton());
      fireEvent.change(screen.getByLabelText(/^Số tiền \(VND\)/), { target: { value: '1.000.000' } });
      fireEvent.change(screen.getByLabelText(/^Số chứng từ/), { target: { value: 'UNC-01' } });
      fireEvent.submit(document.querySelector('form'));
    };
    const settled = { id: 'r1', totalAmount: 1500000, paidAmount: 1500000, remainingAmount: 0, dueDate: '2026-12-20', status: 'Settled' };

    it('shows the new debt and history at once and hides the button when settled', async () => {
      recordReceivablePayment.mockResolvedValue({ payment: { id: 'p1', amount: 1000000 }, receivable: settled });
      open('/cong-no/r1');
      await screen.findByText('Chưa có lần thanh toán nào');
      getReceivable.mockResolvedValue({
        ...detail, ...settled,
        payments: [{ paidOn: '2026-12-10', amount: 1000000, method: 'BankTransfer', documentNumber: 'UNC-01', note: null, attachments: [], recordedByName: 'Kế toán A', recordedAt: '2026-12-10T18:00:00Z' }],
      });
      await fillAndSave();

      expect(await screen.findByText('Đã thanh toán')).toBeTruthy();
      expect(await screen.findByText('UNC-01')).toBeTruthy();
      expect(screen.queryByRole('dialog')).toBeNull();
      expect(recordButton()).toBeNull();
      expect(getFeedback().toast.title).toBe('Đã ghi nhận 1.000.000 VND.');
    });

    it('refreshes the debt behind the dialog after a lost connection and resends the same key', async () => {
      recordReceivablePayment.mockRejectedValue(new TypeError('Failed to fetch'));
      open('/cong-no/r1');
      await fillAndSave();
      await screen.findByText(/chưa rõ kết quả/);
      await waitFor(() => expect(getReceivable).toHaveBeenCalledTimes(2));
      expect(screen.getByLabelText(/^Số chứng từ/).value).toBe('UNC-01');

      fireEvent.submit(document.querySelector('form'));
      await waitFor(() => expect(recordReceivablePayment).toHaveBeenCalledTimes(2));
      expect(recordReceivablePayment.mock.calls[1][3]).toBe(recordReceivablePayment.mock.calls[0][3]);
    });

    it.each([
      ['the user may only view', ['Settlement.View'], {}],
      ['nothing is owed', ['Settlement.View', 'Settlement.Create'], settled],
    ])('is not offered when %s', async (_, permissions, figures) => {
      getCurrentUser.mockReturnValue({ id: 'u1', permissions });
      getReceivable.mockResolvedValue({ ...detail, ...figures });
      open('/cong-no/r1');
      await screen.findByText('Chưa có lần thanh toán nào');
      expect(recordButton()).toBeNull();
    });
  });
});
