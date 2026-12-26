// Hàm thuần cho màn hình Đối soát sản lượng và Khóa kỳ sản lượng (PB-38, PB-39, TASK-86);
// có test tự động tại frontend/tests/productionReconciliation.test.js.

import { RECONCILIATION_STATUS_LABELS } from './productionVolume.js';

export const ALLOWED_EVIDENCE_EXTENSIONS = Object.freeze([
  '.pdf', '.doc', '.docx', '.xls', '.xlsx', '.png', '.jpg', '.jpeg',
]);

export const MAX_EVIDENCE_FILES = 10;
export const MAX_EVIDENCE_FILE_BYTES = 10 * 1024 * 1024;
export const MAX_RECONCILIATION_NOTE_LENGTH = 2000;

export const RECONCILIATION_STATUS_BADGES = Object.freeze({
  PendingReconciliation: { status: 'draft', label: RECONCILIATION_STATUS_LABELS.PendingReconciliation },
  PendingCustomerReconciliation: { status: 'warning', label: RECONCILIATION_STATUS_LABELS.PendingCustomerReconciliation },
  Agreed: { status: 'active', label: RECONCILIATION_STATUS_LABELS.Agreed },
  Disputed: { status: 'error', label: RECONCILIATION_STATUS_LABELS.Disputed },
  PendingReReconciliation: { status: 'warning', label: RECONCILIATION_STATUS_LABELS.PendingReReconciliation },
});

export const RECONCILIATION_ACTION_LABELS = Object.freeze({
  SentReconciliation: 'Gửi bản kê yêu cầu đối soát',
  ManualCustomerAgreed: 'Ghi nhận khách hàng đồng ý',
  ManualCustomerDisputed: 'Ghi nhận khách hàng báo sai',
  CustomerPortalConfirmed: 'Khách hàng xác nhận đồng ý trên Cổng khách hàng',
  CustomerPortalDisputed: 'Khách hàng phản hồi báo sai trên Cổng khách hàng',
  PeriodLocked: 'Khóa kỳ sản lượng',
  VolumeAdded: 'Bổ sung sản lượng (hủy đối soát trước đó)',
  VolumeImported: 'Import bổ sung sản lượng (hủy đối soát trước đó)',
  AdjustProductionVolume: 'Điều chỉnh sản lượng (hủy đối soát trước đó)',
  LockedVolumeAdjusted: 'Điều chỉnh sản lượng sau khóa kỳ',
  SeedNote: 'Ghi nhận đối soát',
});

export function buildPeriodsFilterQuery({
  customerId = '',
  contractId = '',
  reconciliationStatus = '',
  lockFilter = 'ALL',
  q = '',
} = {}) {
  const params = new URLSearchParams();
  if (customerId) params.set('customerId', customerId);
  if (contractId) params.set('contractId', contractId);
  if (reconciliationStatus) params.set('reconciliationStatus', reconciliationStatus);
  if (lockFilter === 'LOCKED') params.set('isLocked', 'true');
  else if (lockFilter === 'UNLOCKED') params.set('isLocked', 'false');
  if (q && q.trim()) params.set('q', q.trim());
  return params.toString();
}

export function canExportStatement(statement) {
  return Boolean(statement && Number(statement.totalVolumeRows) > 0);
}

export function canSendReconciliation(statement) {
  if (!statement || Number(statement.totalVolumeRows) <= 0) return false;
  if (!statement.isLocked) return true;
  return statement.reconciliationStatus === 'PendingReReconciliation';
}

export function canRecordManualReconciliation(statement) {
  if (!statement || Number(statement.totalVolumeRows) <= 0) return false;
  if (!statement.isLocked) return true;
  return (
    statement.reconciliationStatus === 'PendingReReconciliation'
    || statement.reconciliationStatus === 'PendingCustomerReconciliation'
  );
}

export function evaluateLockEligibility(statement) {
  if (!statement) {
    return { canLock: false, reason: 'Vui lòng chọn kỳ sản lượng cần khóa.' };
  }
  if (statement.isLocked) {
    return { canLock: false, reason: 'Kỳ sản lượng này đã được khóa.' };
  }
  if (Number(statement.totalVolumeRows) <= 0) {
    return { canLock: false, reason: 'Kỳ sản lượng chưa có dữ liệu sản lượng nên không thể khóa kỳ.' };
  }
  if (statement.reconciliationStatus !== 'Agreed') {
    if (statement.reconciliationStatus === 'Disputed') {
      return {
        canLock: false,
        reason: 'Khách hàng đang báo sai số liệu bảng kê. Vui lòng kiểm tra, điều chỉnh và đối soát lại trước khi khóa kỳ.',
      };
    }
    if (statement.reconciliationStatus === 'PendingCustomerReconciliation') {
      return {
        canLock: false,
        reason: 'Bảng kê đang chờ khách hàng phản hồi đối soát, chưa thể khóa kỳ.',
      };
    }
    if (statement.reconciliationStatus === 'PendingReReconciliation') {
      return {
        canLock: false,
        reason: 'Số liệu sản lượng đã thay đổi và đang chờ đối soát lại với khách hàng, chưa thể khóa kỳ.',
      };
    }
    return {
      canLock: false,
      reason: 'Kỳ chỉ khóa được sau khi khách hàng đã đồng ý bảng kê sản lượng.',
    };
  }
  return { canLock: true, reason: null };
}

export function validateManualReconciliation({ decision, note, files = [] } = {}) {
  const errors = {};
  if (decision !== 'Agreed' && decision !== 'Disputed') {
    errors.decision = 'Vui lòng chọn ý kiến khách hàng (Đồng ý hoặc Báo sai).';
  }

  const trimmedNote = (note ?? '').trim();
  if (decision === 'Disputed' && !trimmedNote) {
    errors.note = 'Vui lòng nhập nội dung phản hồi hoặc lý do khách hàng báo sai.';
  } else if (trimmedNote.length > MAX_RECONCILIATION_NOTE_LENGTH) {
    errors.note = `Ghi chú tối đa ${MAX_RECONCILIATION_NOTE_LENGTH} ký tự.`;
  }

  const fileMessages = [];
  if (files.length > MAX_EVIDENCE_FILES) {
    fileMessages.push(`Tối đa ${MAX_EVIDENCE_FILES} tệp đính kèm.`);
  }
  for (const file of files) {
    const name = file?.name ?? '';
    const dot = name.lastIndexOf('.');
    const ext = dot >= 0 ? name.slice(dot).toLowerCase() : '';
    if (!ALLOWED_EVIDENCE_EXTENSIONS.includes(ext)) {
      fileMessages.push(`Tệp "${name}" không đúng định dạng cho phép (${ALLOWED_EVIDENCE_EXTENSIONS.join(', ')}).`);
    } else if (!file.size || file.size <= 0) {
      fileMessages.push(`Tệp "${name}" rỗng.`);
    } else if (file.size > MAX_EVIDENCE_FILE_BYTES) {
      fileMessages.push(`Tệp "${name}" vượt quá 10 MB.`);
    }
  }
  if (fileMessages.length > 0) {
    errors.files = fileMessages.join(' ');
  }

  return errors;
}

export function buildStatementFileName(statement, extension = '.pdf') {
  const code = String(statement?.contractCode ?? 'KySanLuong').replace(/[^a-zA-Z0-9_-]/g, '') || 'KySanLuong';
  const start = String(statement?.periodStart ?? '').replaceAll('-', '');
  const end = String(statement?.periodEnd ?? '').replaceAll('-', '');
  const version = Number(statement?.statementVersion) > 0 ? `v${statement.statementVersion}` : 'XemTruoc';
  return `BangKeSanLuong_${code}_${start}_${end}_${version}${extension}`;
}

export function resolveInitialSendDueDateIso(reconciliationDueAt, now = new Date()) {
  if (!reconciliationDueAt) return '';
  const due = new Date(reconciliationDueAt);
  if (Number.isNaN(due.getTime()) || due.getTime() <= now.getTime()) return '';
  return String(reconciliationDueAt).slice(0, 10);
}
