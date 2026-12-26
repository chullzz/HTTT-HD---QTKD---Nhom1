import { hasPermission, PERMISSIONS } from './permissions.js';

export const ADJUSTMENT_KIND_LABELS = { Adjustment: 'Điều chỉnh', Cancellation: 'Hủy' };

const CLOSED_ADJUSTMENT_STATUSES = ['SigningComplete', 'Published', 'Expired', 'Rejected'];

// Chỉ quyết định nút nào hiện trên màn hình; backend kiểm tra lại quyền và trạng thái.
export function getPaymentSheetActions(sheet, user) {
  const canEdit = Boolean(sheet && user) && hasPermission(user, PERMISSIONS.SettlementCreate);
  const isOwner = canEdit && sheet.createdBy === user.id;
  const hasOpenAdjustment = Boolean(sheet?.adjustments?.some((a) => !CLOSED_ADJUSTMENT_STATUSES.includes(a.status)));
  return {
    canSubmit: isOwner && sheet.status === 'CustomerAgreed',
    canSendForSigning: isOwner && sheet.status === 'Approved' && !hasOpenAdjustment,
    // UC-42: Bảng hủy không phát sinh Công nợ nên không phát hành.
    canPublish: isOwner
      && sheet.status === 'SigningComplete'
      && sheet.adjustmentKind !== 'Cancellation'
      && !hasOpenAdjustment,
    // UC-43: mọi Kế toán có quyền lập, không chỉ người lập bảng gốc.
    canCreateAdjustment: canEdit
      && ['Approved', 'SigningComplete'].includes(sheet.status)
      && !sheet.isAdjustment
      && !hasOpenAdjustment,
  };
}
