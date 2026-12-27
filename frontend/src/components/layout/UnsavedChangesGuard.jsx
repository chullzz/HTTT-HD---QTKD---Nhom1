import React, { useCallback, useEffect, useRef } from 'react';
import { Outlet, useBlocker } from 'react-router';
import { flushUnsavedDrafts, hasUnsavedChanges, isLeavingUnsavedForm } from '../../services/unsavedChanges';
import ConfirmDialog from '../ui/ConfirmDialog';

/** Bọc toàn bộ route: hỏi xác nhận khi rời trang hoặc đóng tab mà còn form chưa lưu (PB-69, TASK-112). */
export default function UnsavedChangesGuard() {
  const draftKept = useRef(true);

  const blocker = useBlocker(useCallback(({ currentLocation, nextLocation }) => {
    if (!isLeavingUnsavedForm(currentLocation, nextLocation)) return false;
    draftKept.current = flushUnsavedDrafts();
    return true;
  }, []));

  useEffect(() => {
    // Trình duyệt chỉ cho dùng hộp thoại có sẵn của nó khi đóng tab hoặc tải lại trang.
    const handleBeforeUnload = (event) => {
      flushUnsavedDrafts();
      if (!hasUnsavedChanges()) return;
      event.preventDefault();
      event.returnValue = '';
    };
    window.addEventListener('beforeunload', handleBeforeUnload);
    window.addEventListener('pagehide', flushUnsavedDrafts);
    return () => {
      window.removeEventListener('beforeunload', handleBeforeUnload);
      window.removeEventListener('pagehide', flushUnsavedDrafts);
    };
  }, []);

  const isBlocked = blocker.state === 'blocked';
  const stay = useCallback(() => blocker.reset?.(), [blocker]);

  return (
    <>
      <Outlet />
      <ConfirmDialog
        isOpen={isBlocked}
        title="Rời trang khi chưa lưu?"
        message={draftKept.current
          ? 'Nội dung bạn nhập chưa được lưu vào hệ thống. Bản nháp được giữ trên trình duyệt này trong 7 ngày để bạn khôi phục khi mở lại form.'
          : 'Nội dung bạn vừa nhập chưa được lưu và sẽ mất nếu rời trang.'}
        cancelLabel="Ở lại"
        confirmLabel="Rời trang"
        destructive
        onConfirm={() => blocker.proceed?.()}
        onCancel={stay}
      />
    </>
  );
}
