// Hàm thuần và hằng số cho tính năng Kiểm tra tính hợp lệ số liệu sản lượng (UC-35, PB-37, TASK-85);
// có test tự động tại frontend/tests/productionValidation.test.js.

export const MAX_ACKNOWLEDGE_NOTE_LENGTH = 1000;

export const PRODUCTION_WARNING_TYPES = Object.freeze({
  DuplicateDocumentNumber: 'DuplicateDocumentNumber',
  OutOfContractTerm: 'OutOfContractTerm',
  ServiceOutOfScope: 'ServiceOutOfScope',
  AbnormalQuantity: 'AbnormalQuantity',
});

export const PRODUCTION_WARNING_STATUSES = Object.freeze({
  Open: 'Open',
  Acknowledged: 'Acknowledged',
});

export const PRODUCTION_WARNING_TYPE_META = Object.freeze({
  DuplicateDocumentNumber: {
    label: 'Trùng số chứng từ',
    shortLabel: 'Trùng chứng từ',
    badgeStatus: 'error',
  },
  OutOfContractTerm: {
    label: 'Ngoài thời hạn HĐ / kỳ',
    shortLabel: 'Ngoài hạn HĐ',
    badgeStatus: 'error',
  },
  ServiceOutOfScope: {
    label: 'Dịch vụ ngoài phạm vi HĐ / bảng giá',
    shortLabel: 'Ngoài phạm vi DV',
    badgeStatus: 'warning',
  },
  AbnormalQuantity: {
    label: 'Khối lượng biến động dị thường',
    shortLabel: 'KL dị thường',
    badgeStatus: 'warning',
  },
});

export const PRODUCTION_WARNING_STATUS_META = Object.freeze({
  Open: {
    label: 'Chờ kiểm tra',
    badgeStatus: 'warning',
  },
  Acknowledged: {
    label: 'Đã xác nhận',
    badgeStatus: 'active',
  },
});

export function canRunProductionValidation({
  isLocked = false,
  canImport = false,
  canReconcile = false,
} = {}) {
  if (isLocked) return false;
  return Boolean(canImport || canReconcile);
}

export function canAcknowledgeProductionWarning(
  warning,
  { isLocked = false, canImport = false, canReconcile = false } = {}
) {
  if (!warning) return false;
  return canRunProductionValidation({ isLocked, canImport, canReconcile });
}

export function validateAcknowledgeNote(note) {
  const trimmed = (note ?? '').trim();
  if (!trimmed) {
    return 'Vui lòng nhập ghi chú xác nhận khi bỏ qua cảnh báo.';
  }
  if (trimmed.length > MAX_ACKNOWLEDGE_NOTE_LENGTH) {
    return `Ghi chú tối đa ${MAX_ACKNOWLEDGE_NOTE_LENGTH} ký tự.`;
  }
  return null;
}

export function filterProductionWarnings(
  warnings = [],
  { warningType = '', status = '' } = {}
) {
  const list = Array.isArray(warnings) ? warnings : [];
  return list.filter((item) => {
    if (warningType && item.warningType !== warningType) return false;
    if (status && item.status !== status) return false;
    return true;
  });
}

export function countWarningsByType(warnings = []) {
  const counts = {
    DuplicateDocumentNumber: 0,
    OutOfContractTerm: 0,
    ServiceOutOfScope: 0,
    AbnormalQuantity: 0,
  };
  for (const item of Array.isArray(warnings) ? warnings : []) {
    if (item?.warningType && Object.hasOwn(counts, item.warningType)) {
      counts[item.warningType] += 1;
    }
  }
  return counts;
}

/**
 * Gom danh sách cảnh báo theo từng dòng sản lượng (gồm cả volumeId chính và relatedVolumeIds)
 * để đánh dấu trực tiếp trên bảng dòng sản lượng.
 */
export function groupWarningsByVolumeId(warnings = []) {
  const map = new Map();
  for (const warning of Array.isArray(warnings) ? warnings : []) {
    if (!warning) continue;
    const ids = new Set();
    if (warning.volumeId) ids.add(warning.volumeId);
    for (const relId of Array.isArray(warning.relatedVolumeIds) ? warning.relatedVolumeIds : []) {
      if (relId) ids.add(relId);
    }
    for (const id of ids) {
      if (!map.has(id)) map.set(id, []);
      map.get(id).push(warning);
    }
  }
  return map;
}

export function formatDeviationPercent(value) {
  if (value == null || value === '' || Number.isNaN(Number(value))) return '';
  const num = Number(value);
  const formatted = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 }).format(Math.abs(num));
  return `${num >= 0 ? '+' : '-'}${formatted}%`;
}
