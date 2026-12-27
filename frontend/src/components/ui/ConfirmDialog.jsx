import React, { useCallback, useEffect, useSyncExternalStore } from 'react';
import { useLocation } from 'react-router';
import { getFeedback, settleConfirm, subscribeFeedback } from '../../services/feedback';
import Button from './Button';
import Modal from './Modal';

/**
 * Hộp thoại xác nhận dùng chung. Trang thường gọi confirmDialog() trong services/feedback.js thay vì dựng trực tiếp.
 * Chỉ dựng trực tiếp khi cần thêm ô không bắt buộc (`children`) hoặc giữ hộp thoại mở trong lúc gửi (`pending`).
 */
export default function ConfirmDialog({
  isOpen,
  title,
  message,
  confirmLabel = 'Xác nhận',
  cancelLabel = 'Hủy',
  destructive = false,
  onConfirm,
  onCancel,
  pending = false,
  children,
}) {
  const close = pending ? () => {} : onCancel;

  return (
    <Modal
      isOpen={isOpen}
      onClose={close}
      title={title}
      maxWidth="max-w-md"
      footer={(
        <>
          <Button variant="secondary" disabled={pending} onClick={close}>{cancelLabel}</Button>
          {/* Focus sẵn để Enter xác nhận được ngay (DESIGN.md, Components 9). */}
          <Button autoFocus disabled={pending} variant={destructive ? 'destructive' : 'primary'} onClick={onConfirm}>{confirmLabel}</Button>
        </>
      )}
    >
      <p className="text-sm text-[#475569] whitespace-pre-line">{message}</p>
      {children}
    </Modal>
  );
}

/** Hiển thị hộp thoại của confirmDialog(). Gắn một lần ở App.jsx. */
export function ConfirmHost() {
  const { confirm } = useSyncExternalStore(subscribeFeedback, getFeedback);
  const { pathname } = useLocation();
  const cancel = useCallback(() => settleConfirm(false), []);

  // Bấm Back khi hộp thoại đang mở: coi như hủy, tránh xác nhận cho trang đã rời.
  useEffect(() => cancel, [pathname, cancel]);

  return (
    <ConfirmDialog
      {...confirm?.options}
      isOpen={Boolean(confirm)}
      onConfirm={() => settleConfirm(true)}
      onCancel={cancel}
    />
  );
}
