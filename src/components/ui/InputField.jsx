import React from 'react';
import { AlertCircle } from 'lucide-react';

export default function InputField({
  label,
  required = false,
  error,
  helperText,
  placeholder,
  value,
  onChange,
  name,
  type = 'text',
  disabled = false,
  readOnly = false,
  icon: Icon,
  tabular = false,
  className = ''
}) {
  return (
    <div className={`flex flex-col gap-1.5 ${className}`}>
      {label && (
        <label className="text-sm font-medium text-[#475569] flex items-center justify-between">
          <span>
            {label} {required && <span className="text-red-500">*</span>}
          </span>
        </label>
      )}

      <div className="relative">
        <input
          type={type}
          name={name}
          value={value ?? ''}
          onChange={onChange}
          disabled={disabled}
          readOnly={readOnly}
          placeholder={placeholder}
          className={`w-full h-10 px-3 ${Icon ? 'pr-10' : ''} rounded border text-sm text-[#0F172A] outline-none transition-all ${
            tabular ? 'tabular-nums' : ''
          } ${
            disabled ? 'bg-[#F1F5F9] text-[#94A3B8] cursor-not-allowed' : 'bg-white'
          } ${
            error
              ? 'border-[#BE123C] focus:ring-1 focus:ring-[#BE123C]'
              : 'border-[#CBD5E1] focus:border-[#0284C7] focus:ring-1 focus:ring-[#0284C7]'
          }`}
        />
        {Icon && (
          <div className="absolute right-3 top-3 text-[#64748B] pointer-events-none">
            <Icon size={16} />
          </div>
        )}
      </div>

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

