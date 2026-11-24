import React from 'react';
import { AlertCircle } from 'lucide-react';

export default function TextareaField({
  label,
  required = false,
  error,
  helperText,
  placeholder,
  value,
  onChange,
  name,
  rows = 4,
  maxLength,
  disabled = false,
  className = ''
}) {
  return (
    <div className={`flex flex-col gap-1.5 ${className}`}>
      {label && (
        <label className="text-sm font-medium text-[#475569]">
          {label} {required && <span className="text-red-500">*</span>}
        </label>
      )}

      <textarea
        rows={rows}
        name={name}
        value={value ?? ''}
        onChange={onChange}
        disabled={disabled}
        placeholder={placeholder}
        maxLength={maxLength}
        className={`w-full p-3 rounded border text-sm text-[#0F172A] outline-none resize-none leading-relaxed transition-all ${
          disabled ? 'bg-[#F1F5F9] text-[#94A3B8] cursor-not-allowed' : 'bg-white'
        } ${
          error
            ? 'border-[#BE123C] focus:ring-1 focus:ring-[#BE123C]'
            : 'border-[#CBD5E1] focus:border-[#0284C7] focus:ring-1 focus:ring-[#0284C7]'
        }`}
      />

      {error ? (
        <p className="flex items-center text-xs text-[#BE123C] mt-0.5">
          <AlertCircle size={13} className="mr-1 shrink-0" />
          <span>{error}</span>
        </p>
      ) : helperText ? (
        <p className="text-xs text-[#64748B] mt-0.5">{helperText}</p>
      ) : null}
    </div>
  );
}

