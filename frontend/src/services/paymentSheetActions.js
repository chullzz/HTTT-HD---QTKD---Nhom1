import { hasPermission, PERMISSIONS } from './permissions.js';

// Chỉ quyết định nút nào hiện trên màn hình; backend kiểm tra lại quyền và trạng thái.
export function getPaymentSheetActions(sheet, user) {
  const isOwner = Boolean(sheet && user && sheet.createdBy === user.id)
    && hasPermission(user, PERMISSIONS.SettlementCreate);
  return {
    canSubmit: isOwner && sheet.status === 'CustomerAgreed',
    canSendForSigning: isOwner && sheet.status === 'Approved',
  };
}
