import { formatDate } from '../../services/dateFormatting';
import React, { useRef } from 'react';
import { Calendar } from 'lucide-react';
import InputField from './InputField';

// Ngày trên giao diện là DD/MM/YYYY; API và input type="date" dùng yyyy-MM-dd.
export function dmyToIso(text) {
  const match = /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec((text ?? '').trim());
  if (!match) return null;
  const [, d, m, y] = match.map(Number);
  const date = new Date(y, m - 1, d);
  if (date.getFullYear() !== y || date.getMonth() !== m - 1 || date.getDate() !== d) return null;
  return `${y}-${String(m).padStart(2, '0')}-${String(d).padStart(2, '0')}`;
}

export function isoToDmy(iso) {
  return formatDate(iso, '');
}

/**
 * Ô ngày DD/MM/YYYY: gõ tay được, hoặc bấm icon để chọn trên lịch của trình duyệt.
 * onChange nhận chuỗi DD/MM/YYYY. min, max dạng yyyy-MM-dd, chỉ giới hạn ngày chọn được trên lịch.
 */
export default function DateField({ value, onChange, min, max, disabled = false, ...inputProps }) {
  const pickerRef = useRef(null);
  const wrapperRef = useRef(null);

  const openPicker = () => {
    const picker = pickerRef.current;
    try {
      picker.showPicker();
    } catch {
      // Trình duyệt cũ không có showPicker: quay về gõ tay.
      wrapperRef.current?.querySelector('input[type="text"]')?.focus();
    }
  };

  return (
    <div ref={wrapperRef}>
      <InputField
        {...inputProps}
        type="text"
        value={value}
        onChange={(e) => onChange(e.target.value)}
        disabled={disabled}
        placeholder="DD/MM/YYYY"
        icon={Calendar}
        onIconClick={openPicker}
        iconLabel={inputProps.label ? `Chọn ${inputProps.label.toLowerCase()} trên lịch` : 'Chọn ngày trên lịch'}
        tabular
      >
        {/* Nằm trùng ô nhập để lịch mở ngay dưới ô, nhưng không nhìn thấy và không nhận cú bấm. */}
        <input
          ref={pickerRef}
          type="date"
          tabIndex={-1}
          aria-hidden="true"
          value={dmyToIso(value) ?? ''}
          min={min || undefined}
          max={max || undefined}
          disabled={disabled}
          onChange={(e) => onChange(isoToDmy(e.target.value))}
          className="absolute inset-0 w-full h-full opacity-0 pointer-events-none"
        />
      </InputField>
    </div>
  );
}
