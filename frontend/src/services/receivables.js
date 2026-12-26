export const RECEIVABLE_STATUS_LABELS = {
  Outstanding: 'Chưa thanh toán',
  PartiallyPaid: 'Thanh toán một phần',
  Settled: 'Đã thanh toán',
  Overdue: 'Quá hạn',
};

export const RECEIVABLE_STATUS_BADGES = {
  Outstanding: 'warning',
  PartiallyPaid: 'warning',
  Settled: 'active',
  Overdue: 'error',
};

export const PAYMENT_METHOD_LABELS = {
  BankTransfer: 'Chuyển khoản',
  Cash: 'Tiền mặt',
};

export const DEFAULT_DUE_DAYS = 30;

const DAY_MS = 24 * 60 * 60 * 1000;
const VN_OFFSET_MS = 7 * 60 * 60 * 1000;

/** Ngày theo giờ Việt Nam cộng thêm số ngày, dạng yyyy-MM-dd. */
export function vietnamDay(now = Date.now(), addDays = 0) {
  return new Date(now + VN_OFFSET_MS + addDays * DAY_MS).toISOString().slice(0, 10);
}
