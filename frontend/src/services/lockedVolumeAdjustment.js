// Hàm thuần cho hộp thoại Điều chỉnh sản lượng sau khóa kỳ (UC-46, PB-48, TASK-87);
// có test ở tests/lockedVolumeAdjustment.test.js.

import { PERMISSIONS, hasPermission } from './permissions.js';
import { parseQuantityInput } from './productionVolume.js';

export const MAX_ADJUSTMENT_REASON_LENGTH = 500;

const PAYMENT_SHEET_STATUS_LABELS = Object.freeze({
  Draft: 'Nháp',
  PendingApproval: 'Chờ duyệt',
  RevisionRequested: 'Yêu cầu sửa',
  Approved: 'Đã duyệt',
  Signing: 'Đang ký',
  SigningComplete: 'Ký hoàn tất',
  Published: 'Đã phát hành',
});

const REQUIRED_ACTION_LABELS = Object.freeze({
  Recalculate: 'Kế toán tính lại bảng này sau khi khách hàng đồng ý lại.',
  CreateAdjustment: 'Không sửa trực tiếp bảng này. Kế toán cần lập hồ sơ điều chỉnh.',
  ContactAccounting: 'Bảng đã phát hành cho khách hàng. Hãy báo Kế toán rà soát công nợ.',
});

/** Nút sửa chỉ hiện với người có quyền đặc biệt và khi kỳ đã khóa. */
export function canAdjustLockedVolume(user, isLocked) {
  return Boolean(isLocked) && hasPermission(user, PERMISSIONS.VolumeAdjustLocked);
}

export function describeAffectedSheet(sheet) {
  return {
    status: PAYMENT_SHEET_STATUS_LABELS[sheet.status] ?? sheet.status,
    action: REQUIRED_ACTION_LABELS[sheet.requiredAction] ?? '',
  };
}

/** Kiểm tra trước khi gửi; trả về { errors, body }, body là null khi còn lỗi. */
export function buildAdjustmentRequest({ quantity, reason, currentQuantity, acknowledged }) {
  const errors = {};
  const parsed = parseQuantityInput(quantity);
  const trimmedReason = (reason ?? '').trim();

  if (!(quantity ?? '').trim()) errors.newQuantity = 'Vui lòng nhập số lượng mới.';
  else if (parsed.error) errors.newQuantity = parsed.error;
  else if (!/^\d+(\.\d{1,4})?$/.test(parsed.value)) {
    errors.newQuantity = 'Số lượng không được âm và có tối đa 4 chữ số thập phân.';
  } else if (Number(parsed.value) === Number(currentQuantity)) {
    errors.newQuantity = 'Số lượng mới phải khác số lượng hiện tại.';
  }

  if (!trimmedReason) errors.reason = 'Vui lòng nhập lý do điều chỉnh.';
  else if (trimmedReason.length > MAX_ADJUSTMENT_REASON_LENGTH) {
    errors.reason = `Lý do điều chỉnh tối đa ${MAX_ADJUSTMENT_REASON_LENGTH} ký tự.`;
  }

  if (Object.keys(errors).length > 0) return { errors, body: null };
  return {
    errors,
    body: {
      newQuantity: Number(parsed.value),
      reason: trimmedReason,
      expectedQuantity: currentQuantity,
      acknowledgePaymentSheets: Boolean(acknowledged),
    },
  };
}

/** Lỗi 400 theo trường của API thành lỗi hiển thị trên form. */
export function toFieldErrors(error) {
  const source = error?.payload?.errors ?? {};
  return Object.fromEntries(['newQuantity', 'reason']
    .filter((field) => source[field]?.length > 0)
    .map((field) => [field, source[field][0]]));
}
