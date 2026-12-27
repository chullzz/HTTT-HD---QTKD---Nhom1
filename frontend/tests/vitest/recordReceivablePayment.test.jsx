import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import RecordReceivablePaymentModal from '../../src/components/payment-sheets/RecordReceivablePaymentModal';
import { ApiError } from '../../src/services/api';
import { recordReceivablePayment } from '../../src/services/receivablePaymentApi';

vi.mock('../../src/services/receivablePaymentApi', () => ({ recordReceivablePayment: vi.fn() }));

const receivable = { id: 'r1', paymentSheetCode: 'TT-2026-0001', customerName: 'Công ty Khách hàng', remainingAmount: 2_000_000 };
const onClose = vi.fn();
const onRecorded = vi.fn();
const onFailed = vi.fn();

const dialog = (isOpen = true) => (
  <RecordReceivablePaymentModal receivable={receivable} isOpen={isOpen} onClose={onClose} onRecorded={onRecorded} onFailed={onFailed} />
);
const type = (label, value) => fireEvent.change(screen.getByLabelText(label), { target: { value } });
const save = () => fireEvent.submit(document.querySelector('form'));
const fill = () => {
  type(/^Số tiền/, '1.500.000,50');
  type(/^Số chứng từ/, ' UNC-01 ');
};
const keyOfCall = (index) => recordReceivablePayment.mock.calls[index][3];

beforeEach(() => {
  vi.resetAllMocks();
  // 20:00 ngày 26/12 UTC là 03:00 ngày 27/12 giờ Việt Nam.
  vi.spyOn(Date, 'now').mockReturnValue(Date.UTC(2026, 11, 26, 20));
});
afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

describe('RecordReceivablePaymentModal', () => {
  it('sends the entered payment with its document files', async () => {
    const result = { payment: { id: 'p1' }, receivable: { remainingAmount: 499_999.5 } };
    recordReceivablePayment.mockResolvedValue(result);
    render(dialog());
    fill();
    type('Phương thức *', 'Cash');
    const file = new File(['x'], 'unc.pdf', { type: 'application/pdf' });
    fireEvent.change(document.querySelector('input[type="file"]'), { target: { files: [file] } });
    save();

    await waitFor(() => expect(onRecorded).toHaveBeenCalledWith(result));
    expect(recordReceivablePayment).toHaveBeenCalledWith('r1', {
      amount: '1500000.50', paidAt: '2026-12-27', method: 'Cash', documentNumber: 'UNC-01', note: '',
    }, [file], expect.stringMatching(/^[0-9a-f-]{36}$/));
  });

  it.each([
    [/^Số tiền/, '', 'Vui lòng nhập số tiền.'],
    [/^Số tiền/, '0', 'Số tiền phải lớn hơn 0.'],
    [/^Số tiền/, '-5', 'Số tiền không hợp lệ. Ví dụ: 1.500.000 hoặc 1.500.000,50.'],
    [/^Số tiền/, '2.000.000,01', 'Số tiền vượt số còn nợ 2.000.000 VND.'],
    [/^Ngày thanh toán/, '28/12/2026', 'Ngày thanh toán không được ở tương lai.'],
    [/^Ngày thanh toán/, '31/02/2026', 'Ngày thanh toán không đúng định dạng DD/MM/YYYY.'],
    [/^Số chứng từ/, ' ', 'Vui lòng nhập số chứng từ.'],
  ])('rejects %s = "%s" before sending', (label, value, message) => {
    render(dialog());
    fill();
    type(label, value);
    save();
    expect(screen.getByText(message)).toBeTruthy();
    expect(recordReceivablePayment).not.toHaveBeenCalled();
  });

  it('rejects a file of the wrong type', () => {
    render(dialog());
    fill();
    fireEvent.change(document.querySelector('input[type="file"]'), { target: { files: [new File(['x'], 'a.exe')] } });
    save();
    expect(screen.getByText('Tệp a.exe sai định dạng cho phép.')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Gỡ tệp a.exe' }));
    expect(screen.queryByText('Tệp a.exe sai định dạng cho phép.')).toBeNull();
  });

  it('keeps the form and the key after a lost connection, even when reopened, and renews it for changed content', async () => {
    recordReceivablePayment.mockRejectedValue(new TypeError('Failed to fetch'));
    const { rerender } = render(dialog());
    fill();
    save();
    await screen.findByText(/chưa rõ kết quả/);
    expect(screen.getByLabelText(/^Số tiền/).value).toBe('1.500.000,50');
    expect(onFailed).toHaveBeenCalledTimes(1);

    rerender(dialog(false));
    rerender(dialog());
    fill();
    save();
    await waitFor(() => expect(recordReceivablePayment).toHaveBeenCalledTimes(2));
    await screen.findByText(/chưa rõ kết quả/);
    expect(keyOfCall(1)).toBe(keyOfCall(0));

    type(/^Số tiền/, '1.000');
    save();
    await waitFor(() => expect(recordReceivablePayment).toHaveBeenCalledTimes(3));
    expect(keyOfCall(2)).not.toBe(keyOfCall(0));
  });

  it('uses a new key for an identical payment after a success', async () => {
    recordReceivablePayment.mockResolvedValue({});
    const { rerender } = render(dialog());
    fill();
    save();
    await waitFor(() => expect(onRecorded).toHaveBeenCalledTimes(1));
    rerender(dialog(false));
    rerender(dialog());
    fill();
    save();
    await waitFor(() => expect(onRecorded).toHaveBeenCalledTimes(2));
    expect(keyOfCall(1)).not.toBe(keyOfCall(0));
  });

  it('shows the server error on its field and asks the page to refresh when the debt changed', async () => {
    recordReceivablePayment.mockRejectedValue(new ApiError(400, 'Thông tin thanh toán chưa hợp lệ.', {
      errors: { amount: ['Số tiền vượt số còn nợ 500 VND.'] }, remainingAmount: 500,
    }));
    render(dialog());
    fill();
    save();
    expect(await screen.findByText('Số tiền vượt số còn nợ 500 VND.')).toBeTruthy();
    expect(onFailed).toHaveBeenCalledTimes(1);
    expect(onRecorded).not.toHaveBeenCalled();
  });
});
