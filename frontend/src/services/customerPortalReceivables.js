// Hàm thuần chuẩn hóa nhãn trạng thái, query string, phương thức thanh toán và kiểm tra tệp
// cho Cổng khách hàng (Công nợ & Đề nghị đối chiếu công nợ, TASK-97).

export const RECEIVABLE_PORTAL_STATUS_META = {
  Outstanding: { badge: 'warning', label: 'Chưa thanh toán' },
  PartiallyPaid: { badge: 'warning', label: 'Thanh toán một phần' },
  Settled: { badge: 'active', label: 'Đã thanh toán' },
  Overdue: { badge: 'error', label: 'Quá hạn' },
};

export const RECONCILIATION_STATUS_META = {
  Submitted: { badge: 'warning', label: 'Chờ tiếp nhận' },
  InProgress: { badge: 'warning', label: 'Đang xử lý' },
  Resolved: { badge: 'active', label: 'Đã xử lý' },
  Closed: { badge: 'draft', label: 'Đã đóng' },
};

export const PAYMENT_METHOD_LABELS = {
  BankTransfer: 'Chuyển khoản ngân hàng',
  Cash: 'Tiền mặt',
  Offset: 'Bù trừ công nợ',
  Other: 'Khác',
};

export const ALLOWED_PROOF_EXTENSIONS = [
  '.pdf',
  '.doc',
  '.docx',
  '.xls',
  '.xlsx',
  '.png',
  '.jpg',
  '.jpeg',
];

export const MAX_PROOF_FILES = 10;
export const MAX_PROOF_FILE_SIZE_BYTES = 10 * 1024 * 1024;

export function getReceivableStatusMeta(status) {
  return RECEIVABLE_PORTAL_STATUS_META[status] ?? {
    badge: 'draft',
    label: status || 'Không xác định',
  };
}

export function getReconciliationStatusMeta(status) {
  return RECONCILIATION_STATUS_META[status] ?? {
    badge: 'draft',
    label: status || 'Không xác định',
  };
}

export function getPaymentMethodLabel(method) {
  if (!method) return '—';
  return PAYMENT_METHOD_LABELS[method] ?? method;
}

export function buildCustomerReceivablesQuery({
  fromDate = '',
  toDate = '',
  paymentSheetId = '',
  status = '',
} = {}) {
  const params = new URLSearchParams();
  if (fromDate) params.set('fromDate', fromDate);
  if (toDate) params.set('toDate', toDate);
  if (paymentSheetId) params.set('paymentSheetId', paymentSheetId);
  if (status) params.set('status', status);
  return params.toString();
}

export function buildReceivableDetailQuery({
  paidFrom = '',
  paidTo = '',
} = {}) {
  const params = new URLSearchParams();
  if (paidFrom) params.set('paidFrom', paidFrom);
  if (paidTo) params.set('paidTo', paidTo);
  return params.toString();
}

export function buildReconciliationRequestsQuery({
  requestCode = '',
  receivableId = '',
  paymentSheetId = '',
  status = '',
} = {}) {
  const params = new URLSearchParams();
  if (requestCode) params.set('requestCode', requestCode.trim());
  if (receivableId) params.set('receivableId', receivableId);
  if (paymentSheetId) params.set('paymentSheetId', paymentSheetId);
  if (status) params.set('status', status);
  return params.toString();
}

export function validateProofFiles(files = []) {
  const list = Array.from(files ?? []);
  const errors = [];

  if (list.length > MAX_PROOF_FILES) {
    errors.push(`Chỉ được đính kèm tối đa ${MAX_PROOF_FILES} tệp mỗi lần gửi.`);
  }

  for (const file of list) {
    const name = file?.name ?? '';
    const dotIndex = name.lastIndexOf('.');
    const ext = dotIndex >= 0 ? name.slice(dotIndex).toLowerCase() : '';
    if (!ext || !ALLOWED_PROOF_EXTENSIONS.includes(ext)) {
      errors.push(`Tệp "${name || 'không tên'}" sai định dạng cho phép (${ALLOWED_PROOF_EXTENSIONS.join(', ')}).`);
    }
    if (typeof file?.size === 'number' && file.size <= 0) {
      errors.push(`Tệp "${name}" không có nội dung.`);
    } else if (typeof file?.size === 'number' && file.size > MAX_PROOF_FILE_SIZE_BYTES) {
      errors.push(`Tệp "${name}" vượt quá dung lượng tối đa 10 MB.`);
    }
  }

  return errors;
}

export function formatFileSize(bytes) {
  if (!Number.isFinite(bytes) || bytes < 0) return '—';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

export function formatDateTimeVn(value) {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '—';
  return date.toLocaleString('vi-VN', {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  });
}
