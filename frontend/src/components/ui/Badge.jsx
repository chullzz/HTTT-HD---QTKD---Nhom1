import React from 'react';

export default function Badge({
  status,
  variant,
  text,
  children,
  className = ''
}) {
  const styles = {
    active: {
      bg: 'bg-[#F0FDF4]',
      text: 'text-[#15803D]',
      border: 'border-[#BBF7D0]',
      dot: 'bg-[#16A34A]',
      defaultLabel: 'Đang hoạt động'
    },
    draft: {
      bg: 'bg-[#F1F5F9]',
      text: 'text-[#475569]',
      border: 'border-[#CBD5E1]',
      dot: 'bg-[#64748B]',
      defaultLabel: 'Nháp'
    },
    error: {
      bg: 'bg-[#FFF1F2]',
      text: 'text-[#BE123C]',
      border: 'border-[#FECDD3]',
      dot: 'bg-[#E11D48]',
      defaultLabel: 'Lỗi'
    },
    warning: {
      bg: 'bg-[#FFFBEB]',
      text: 'text-[#B45309]',
      border: 'border-[#FDE68A]',
      dot: 'bg-[#D97706]',
      defaultLabel: 'Chờ duyệt'
    }
  };

  // Chuẩn hóa key trạng thái từ status hoặc variant
  const rawKey = status || variant || 'active';
  let resolvedKey = 'active';

  if (rawKey === 'warning' || rawKey === 'pending_legal' || rawKey === 'pending_director' || rawKey === 'pending') {
    resolvedKey = 'warning';
  } else if (rawKey === 'error' || rawKey === 'revision_requested' || rawKey === 'rejected' || rawKey === 'danger') {
    resolvedKey = 'error';
  } else if (rawKey === 'draft' || rawKey === 'info' || rawKey === 'neutral') {
    resolvedKey = 'draft';
  } else if (styles[rawKey]) {
    resolvedKey = rawKey;
  }

  const current = styles[resolvedKey];
  const label = text ?? children ?? current.defaultLabel;

  return (
    <span
      className={`inline-flex items-center gap-1.5 px-2 py-0.5 rounded border text-xs font-medium leading-none ${current.bg} ${current.text} ${current.border} ${className}`}
    >
      <span className={`w-1.5 h-1.5 rounded-full shrink-0 ${current.dot}`} />
      <span>{label}</span>
    </span>
  );
}
