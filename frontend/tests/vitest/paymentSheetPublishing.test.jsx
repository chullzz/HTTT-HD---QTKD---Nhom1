import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import PaymentSheetPublishingSection from '../../src/components/payment-sheets/PaymentSheetPublishingSection';
import PublishPaymentSheetModal from '../../src/components/payment-sheets/PublishPaymentSheetModal';
import ToastHost from '../../src/components/ui/ToastHost';
import { dismissToast } from '../../src/services/feedback';
import { downloadSignedPaymentSheetPdf, publishPaymentSheet } from '../../src/services/paymentSheetApi';
import { vietnamDay } from '../../src/services/receivables';

vi.mock('../../src/services/paymentSheetApi', () => ({
  publishPaymentSheet: vi.fn(),
  downloadSignedPaymentSheetPdf: vi.fn(),
}));

const formatCurrency = (value) => `${value} ₫`;
const sheet = {
  id: 's1',
  code: 'TT-2026-0001',
  status: 'SigningComplete',
  customerName: 'Công ty Khách hàng',
  contractCode: 'HD-2026-0001',
  paymentTerms: 'Thanh toán trong 45 ngày.',
  grandTotal: 1100,
  signing: {
    sessionId: 'p1',
    status: 'Signed',
    rounds: [
      { order: 1, party: 'Director', signerName: 'Giám đốc A', status: 'Signed', signedAt: '2026-12-20T20:00:00Z' },
      { order: 2, party: 'Customer', signerName: 'Đại diện B', status: 'Signed', signedAt: '2026-12-21T03:00:00Z' },
    ],
  },
  receivable: null,
};
const receivable = { id: 'r1', totalAmount: 1100, paidAmount: 100, remainingAmount: 1000, dueDate: '2027-01-25', status: 'Overdue' };

afterEach(() => {
  cleanup();
  dismissToast();
});

describe('PublishPaymentSheetModal', () => {
  const onPublished = vi.fn();
  const onFailed = vi.fn();
  const dialog = (extra = {}) => (
    <MemoryRouter>
      <PublishPaymentSheetModal sheet={{ ...sheet, ...extra }} isOpen onClose={vi.fn()} onPublished={onPublished} onFailed={onFailed} formatCurrency={formatCurrency} />
    </MemoryRouter>
  );
  const openDialog = (extra) => render(dialog(extra));
  const dueDateInput = () => screen.getByLabelText(/^Hạn thanh toán/);
  const confirm = () => fireEvent.click(screen.getByRole('button', { name: 'Xác nhận phát hành' }));

  beforeEach(() => {
    vi.clearAllMocks();
    // 20:00 ngày 26/12 UTC là 03:00 ngày 27/12 giờ Việt Nam.
    vi.spyOn(Date, 'now').mockReturnValue(Date.UTC(2026, 11, 26, 20));
  });
  afterEach(() => vi.restoreAllMocks());

  it('shows the amount and contract terms and sends the prefilled due date', async () => {
    publishPaymentSheet.mockResolvedValue({ ...sheet, status: 'Published' });
    openDialog();
    expect(screen.getByText('1100 ₫')).toBeTruthy();
    expect(screen.getByText('Thanh toán trong 45 ngày.')).toBeTruthy();
    expect(dueDateInput().value).toBe('26/01/2027');

    confirm();
    await waitFor(() => expect(onPublished).toHaveBeenCalledWith(expect.objectContaining({ status: 'Published' })));
    expect(publishPaymentSheet).toHaveBeenCalledWith('s1', '2027-01-26');
  });

  it.each([
    ['', 'Vui lòng nhập hạn thanh toán.'],
    ['31/02/2027', 'Hạn thanh toán không đúng định dạng DD/MM/YYYY.'],
    ['26/12/2026', 'Hạn thanh toán không được trước ngày phát hành.'],
  ])('keeps the form and shows the field error for "%s"', (value, message) => {
    openDialog();
    fireEvent.change(dueDateInput(), { target: { value } });
    confirm();
    expect(screen.getByText(message)).toBeTruthy();
    expect(dueDateInput().value).toBe(value);
    expect(publishPaymentSheet).not.toHaveBeenCalled();
  });

  it('shows a due date error returned by the server at the field', async () => {
    publishPaymentSheet.mockRejectedValue(Object.assign(new Error('Hạn thanh toán chưa hợp lệ.'), { payload: { errors: { dueDate: ['Hạn sai.'] } } }));
    openDialog();
    confirm();
    expect(await screen.findByText('Hạn sai.')).toBeTruthy();
    expect(dueDateInput().getAttribute('aria-invalid')).toBe('true');
    expect(onFailed).not.toHaveBeenCalled();
  });

  it('allows retrying after a failure and keeps the entered due date', async () => {
    publishPaymentSheet.mockRejectedValue(Object.assign(new Error('Chưa lấy được bản PDF đã ký.'), { payload: { currentStatus: 'SigningComplete' } }));
    openDialog();
    fireEvent.change(dueDateInput(), { target: { value: '10/02/2027' } });
    confirm();
    expect(await screen.findByText('Chưa lấy được bản PDF đã ký.')).toBeTruthy();
    expect(onFailed).toHaveBeenCalledOnce();
    expect(dueDateInput().value).toBe('10/02/2027');
    expect(screen.getByRole('button', { name: 'Xác nhận phát hành' }).disabled).toBe(false);
  });

  it('stops offering publishing when the sheet was already published', async () => {
    publishPaymentSheet.mockRejectedValue(Object.assign(new Error('Đã phát hành trước đó.'), { payload: { currentStatus: 'Published', receivable } }));
    openDialog();
    confirm();
    expect((await screen.findByRole('link', { name: 'Xem khoản Công nợ đã có' })).getAttribute('href')).toBe('/cong-no/r1');
    expect(screen.queryByRole('button', { name: 'Xác nhận phát hành' })).toBeNull();
    expect(screen.queryByText('Chưa phát hành được')).toBeNull();
  });

  it('reports the sheet as published when the reload shows the failed request was saved', async () => {
    publishPaymentSheet.mockRejectedValue(Object.assign(new Error('Chưa xác nhận được kết quả.'), { payload: {} }));
    const { rerender } = openDialog();
    confirm();
    expect(await screen.findByText('Chưa phát hành được')).toBeTruthy();

    rerender(dialog({ status: 'Published', receivable }));
    expect(screen.getByText('Bảng này đã phát hành')).toBeTruthy();
    expect(screen.queryByText('Chưa phát hành được')).toBeNull();
    expect(screen.getByRole('link', { name: 'Xem khoản Công nợ đã có' })).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Xác nhận phát hành' })).toBeNull();
  });

  it.each([null, '   '])('says so when the contract has no payment terms (%j)', (paymentTerms) => {
    openDialog({ paymentTerms });
    expect(screen.getByText('Hợp đồng chưa ghi điều khoản thanh toán.')).toBeTruthy();
  });

  it('links to the open adjustment that blocks publishing', async () => {
    publishPaymentSheet.mockRejectedValue(Object.assign(new Error('Đang có hồ sơ.'), {
      payload: { currentStatus: 'SigningComplete', openAdjustmentId: 'a1', openAdjustmentCode: 'TT-2026-0002' },
    }));
    openDialog();
    confirm();
    expect((await screen.findByRole('link', { name: 'Mở hồ sơ TT-2026-0002' })).getAttribute('href')).toBe('/bang-thanh-toan/a1');
  });
});

describe('PaymentSheetPublishingSection', () => {
  it('shows every signing round in Vietnam time and no receivable before publishing', () => {
    render(<PaymentSheetPublishingSection sheet={sheet} formatCurrency={formatCurrency} />);
    expect(screen.getByText('Ký thành công')).toBeTruthy();
    expect(screen.getByText('Giám đốc A')).toBeTruthy();
    expect(screen.getByText('Đại diện B')).toBeTruthy();
    expect(screen.getByText(/21\/12\/2026|21\/12\/26/, { selector: 'li:first-child span' })).toBeTruthy();
    expect(screen.queryByRole('heading', { name: 'Công nợ' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Tải bản PDF đã ký' })).toBeNull();
  });

  it('shows the receivable and reports a failed download', async () => {
    downloadSignedPaymentSheetPdf.mockRejectedValue(new Error('Không còn bản PDF.'));
    render(
      <MemoryRouter>
        <PaymentSheetPublishingSection sheet={{ ...sheet, status: 'Published', receivable }} formatCurrency={formatCurrency} />
        <ToastHost />
      </MemoryRouter>,
    );
    expect(screen.getByRole('link', { name: 'Xem chi tiết Công nợ' }).getAttribute('href')).toBe('/cong-no/r1');
    for (const text of ['1100 ₫', '100 ₫', '1000 ₫', '25/01/2027', 'Quá hạn']) expect(screen.getByText(text)).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'Tải bản PDF đã ký' }));
    expect(await screen.findByText('Không còn bản PDF.')).toBeTruthy();
  });

  it('renders nothing for a sheet that was never sent for signing', () => {
    const { container } = render(<PaymentSheetPublishingSection sheet={{ ...sheet, signing: null }} formatCurrency={formatCurrency} />);
    expect(container.innerHTML).toBe('');
  });
});

it('vietnamDay rolls over at midnight in Vietnam', () => {
  expect(vietnamDay(Date.UTC(2026, 11, 26, 16, 59))).toBe('2026-12-26');
  expect(vietnamDay(Date.UTC(2026, 11, 26, 17))).toBe('2026-12-27');
});
