import React from 'react';
import { AlertCircle, Inbox, Loader2, RefreshCw } from 'lucide-react';
import Button from './Button';

/** Ba trạng thái của danh sách: đang tải, trống, tải lỗi. Nằm trong <tbody> thì truyền colSpan bằng số cột. */
function StateFrame({ colSpan, children, ...props }) {
  const content = (
    <div {...props} className="px-4 py-10 flex flex-col items-center gap-2 text-center text-sm text-[#475569]">
      {children}
    </div>
  );
  return colSpan ? <tr><td colSpan={colSpan}>{content}</td></tr> : content;
}

export function LoadingState({ message = 'Đang tải…', colSpan }) {
  return (
    <StateFrame colSpan={colSpan} aria-live="polite" aria-busy="true">
      <Loader2 size={24} className="animate-spin text-[#0F766E]" />
      <p>{message}</p>
    </StateFrame>
  );
}

export function EmptyState({ icon: Icon = Inbox, title, hint, action, colSpan }) {
  return (
    <StateFrame colSpan={colSpan}>
      <Icon size={32} className="text-[#94A3B8]" />
      <p className="font-medium text-[#0F172A]">{title}</p>
      {hint && <p>{hint}</p>}
      {action}
    </StateFrame>
  );
}

export function ErrorState({ title = 'Không tải được dữ liệu', message, onRetry, colSpan }) {
  return (
    <StateFrame colSpan={colSpan} role="alert">
      <AlertCircle size={32} className="text-[#BE123C]" />
      <p className="font-medium text-[#BE123C]">{title}</p>
      {message && <p>{message}</p>}
      {onRetry && <Button size="sm" variant="secondary" icon={RefreshCw} onClick={onRetry}>Thử lại</Button>}
    </StateFrame>
  );
}
