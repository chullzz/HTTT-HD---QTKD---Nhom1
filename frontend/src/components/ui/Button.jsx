import React from 'react';

export default function Button({
  children,
  variant = 'primary',
  type = 'button',
  onClick,
  disabled = false,
  icon: Icon,
  className = '',
  size = 'md',
  ...buttonProps
}) {
  const sizeStyles = {
    sm: 'h-8 px-3 text-xs',
    md: 'h-10 px-4 text-sm',
    lg: 'h-11 px-6 text-base'
  };

  const variantStyles = {
    primary: 'bg-[#0F766E] text-white hover:bg-[#115E59] shadow-xs active:bg-[#0b544e]',
    secondary: 'bg-white border border-[#CBD5E1] text-[#0F172A] hover:bg-[#F8FAFC] hover:border-[#94A3B8]',
    destructive: 'bg-white border border-[#FECDD3] text-[#BE123C] hover:bg-[#FFF1F2]',
    ghost: 'text-[#475569] hover:bg-[#F1F5F9] hover:text-[#0F172A]'
  };

  const disabledStyles = 'opacity-50 cursor-not-allowed pointer-events-none';

  return (
    <button
      {...buttonProps}
      type={type}
      onClick={onClick}
      disabled={disabled}
      className={`inline-flex items-center justify-center font-semibold rounded transition-colors whitespace-nowrap ${
        sizeStyles[size] || sizeStyles.md
      } ${variantStyles[variant] || variantStyles.primary} ${
        disabled ? disabledStyles : ''
      } ${className}`}
    >
      {Icon && <Icon size={16} className={`${children ? 'mr-2' : ''} shrink-0`} />}
      {children}
    </button>
  );
}

