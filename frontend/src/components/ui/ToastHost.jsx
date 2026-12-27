import React, { useEffect, useSyncExternalStore } from 'react';
import { X } from 'lucide-react';
import { dismissToast, getFeedback, subscribeFeedback } from '../../services/feedback';
import AlertBanner from './AlertBanner';

const AUTO_HIDE_MS = 5000;

/** Hiển thị toast của showToast(). Gắn một lần ở App.jsx, trong router để nội dung toast chứa được link. */
export default function ToastHost() {
  const { toast } = useSyncExternalStore(subscribeFeedback, getFeedback);
  const needsAttention = toast?.type === 'error' || toast?.type === 'warning';

  useEffect(() => {
    if (!toast || needsAttention) return undefined;
    const timer = setTimeout(dismissToast, AUTO_HIDE_MS);
    return () => clearTimeout(timer);
  }, [toast, needsAttention]);

  if (!toast) return null;

  return (
    <div
      key={toast.id}
      role={needsAttention ? 'alert' : 'status'}
      className="fixed top-4 right-4 z-[60] w-[calc(100%-2rem)] max-w-sm break-words"
    >
      <AlertBanner type={toast.type} title={toast.title} message={toast.message} className="pr-11" />
      <button
        type="button"
        onClick={dismissToast}
        aria-label="Đóng thông báo"
        className="absolute top-2.5 right-2.5 w-7 h-7 rounded flex items-center justify-center text-[#64748B] hover:text-[#0F172A] transition-colors"
      >
        <X className="w-4 h-4" />
      </button>
    </div>
  );
}
