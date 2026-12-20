// Hàm thuần cho màn hình Ghi nhận sản lượng (UC-33, PB-35, TASK-83); có test ở tests/productionVolume.test.js.

export const RECONCILIATION_STATUS_LABELS = Object.freeze({
  PendingReconciliation: 'Chưa đối soát',
  PendingCustomerReconciliation: 'Chờ khách hàng đối soát',
  Agreed: 'Đã đồng ý',
  Disputed: 'Khách hàng báo sai',
  PendingReReconciliation: 'Chờ đối soát lại',
});

// Nhãn cột theo tên trường API, dùng khi báo lỗi từng dòng Excel.
export const IMPORT_FIELD_LABELS = Object.freeze({
  serviceCode: 'Mã dịch vụ',
  occurrenceDate: 'Ngày phát sinh',
  quantity: 'Số lượng',
  documentNumber: 'Số chứng từ',
  documentDate: 'Ngày chứng từ',
});

export const MAX_IMPORT_FILE_BYTES = 10 * 1024 * 1024;

/** Chuỗi truy vấn của các API theo Kỳ sản lượng; ngày dạng yyyy-MM-dd. */
export function buildPeriodQuery(contractId, periodStart, periodEnd) {
  const params = new URLSearchParams();
  params.set('contractId', contractId ?? '');
  params.set('periodStart', periodStart ?? '');
  params.set('periodEnd', periodEnd ?? '');
  return params.toString();
}

/** Kiểm tra sơ bộ ở client trước khi gọi API; trả về { field: message } (rỗng nếu ổn). */
export function validatePeriodInput({ contractId, periodStart, periodEnd }) {
  const errors = {};
  if (!contractId) errors.contractId = 'Vui lòng chọn hợp đồng.';
  if (!periodStart) errors.periodStart = 'Vui lòng nhập ngày bắt đầu kỳ.';
  if (!periodEnd) errors.periodEnd = 'Vui lòng nhập ngày kết thúc kỳ.';
  if (periodStart && periodEnd && periodStart > periodEnd) {
    errors.periodStart = 'Ngày bắt đầu kỳ phải trước hoặc trùng ngày kết thúc kỳ.';
  }
  return errors;
}

/** Kiểm tra sơ bộ tệp Excel: đúng .xlsx và không quá dung lượng. Trả về thông báo lỗi hoặc null. */
export function validateImportFile(file) {
  if (!file) return 'Vui lòng chọn tệp Excel (.xlsx).';
  if (!/\.xlsx$/i.test(file.name ?? '')) return 'Tệp phải có định dạng .xlsx.';
  if (!file.size) return 'Tệp rỗng.';
  if (file.size > MAX_IMPORT_FILE_BYTES) return `Tệp vượt quá ${MAX_IMPORT_FILE_BYTES / (1024 * 1024)} MB.`;
  return null;
}

/**
 * Chuyển lỗi API của Hợp đồng/Kỳ (400 A4a, 409 A4b, 409 kỳ chồng lấn) thành nội dung hiển thị.
 * Trả về null nếu không phải các lỗi này.
 */
export function describePeriodProblem(error) {
  const reason = error?.payload?.reason;
  if (reason === 'ContractNotActiveInPeriod') {
    return {
      title: 'Hợp đồng không còn hiệu lực trong kỳ',
      message: error.payload.detail ?? error.message,
    };
  }
  if (reason === 'PeriodLocked') {
    return {
      title: 'Kỳ sản lượng đã khóa',
      message: `${error.payload.detail ?? error.message} Việc điều chỉnh sau khóa kỳ do Trưởng phòng Khai thác thực hiện.`,
    };
  }
  if (reason === 'PeriodOverlap') {
    return {
      title: 'Kỳ sản lượng chồng lấn',
      message: error.payload.detail ?? error.message,
    };
  }
  return null;
}

/** Nhóm lỗi từng dòng theo số dòng Excel, theo thứ tự dòng tăng dần. */
export function groupErrorsByRow(errorRows) {
  const byRow = new Map();
  for (const error of errorRows ?? []) {
    if (!byRow.has(error.rowNumber)) byRow.set(error.rowNumber, []);
    byRow.get(error.rowNumber).push({
      field: error.field,
      label: IMPORT_FIELD_LABELS[error.field] ?? error.field,
      message: error.message,
    });
  }
  return [...byRow.entries()]
    .sort((a, b) => a[0] - b[0])
    .map(([rowNumber, errors]) => ({ rowNumber, errors }));
}

/** Dòng hợp lệ gửi lại khi xác nhận lưu (chỉ các trường API cần). */
export function toConfirmRows(validRows) {
  return (validRows ?? []).map((row) => ({
    rowNumber: row.rowNumber,
    serviceCode: row.serviceCode,
    occurrenceDate: row.occurrenceDate,
    quantity: row.quantity,
    documentNumber: row.documentNumber,
    documentDate: row.documentDate ?? null,
  }));
}

/**
 * Đổi số lượng người dùng gõ (kiểu Việt Nam) sang dạng API nhận. "1.000" không được đoán là 1 hay 1000:
 * báo lỗi để người dùng ghi rõ.
 */
export function parseQuantityInput(text) {
  const raw = (text ?? '').trim();
  if (/^[1-9]\d{0,2}(\.\d{3})+$/.test(raw)) {
    return { error: `Số lượng "${raw}" dễ hiểu nhầm. Không dùng dấu chấm hàng nghìn; phần thập phân dùng dấu phẩy (ví dụ 12,5).` };
  }
  if (/^[1-9]\d{0,2}(\.\d{3})+,\d+$/.test(raw)) {
    return { value: raw.replaceAll('.', '').replace(',', '.') };
  }
  return { value: raw.replace(',', '.') };
}

export function formatQuantity(value) {
  if (value == null || value === '') return '';
  return new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 4 }).format(Number(value));
}

/**
 * Giữ nguyên Idempotency-Key khi người dùng bấm lưu lại cùng một nội dung (mất mạng, bấm đúp);
 * nội dung đổi thì sinh khóa mới. `signature` là chuỗi mô tả toàn bộ nội dung gửi.
 */
export function nextIdempotencyKey(previous, signature, generate = () => crypto.randomUUID()) {
  return previous?.signature === signature ? previous : { signature, key: generate() };
}
