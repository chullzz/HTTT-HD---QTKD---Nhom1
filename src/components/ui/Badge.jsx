import React from 'react';

export default function Badge({ status = 'active', text, className = '' }) {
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

  const current = styles[status] || styles.active;

  return (
    <span
      className={`inline-flex items-center gap-1.5 px-2 py-0.5 rounded border text-xs font-medium leading-none ${current.bg} ${current.text} ${current.border} ${className}`}
    >
      <span className={`w-1.5 h-1.5 rounded-full shrink-0 ${current.dot}`} />
      <span>{text || current.defaultLabel}</span>
    </span>
  );
}

