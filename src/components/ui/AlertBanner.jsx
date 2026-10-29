import React from 'react';
import { AlertCircle, Check, Info } from 'lucide-react';

export default function AlertBanner({ 
  type = 'info', 
  title, 
  message, 
  children,
  className = '' 
}) {
  const configs = {
    error: {
      container: 'bg-[#FFF1F2] border-[#FECDD3] text-[#BE123C]',
      icon: <AlertCircle size={20} className="text-[#BE123C] shrink-0 mt-0.5" />
    },
    warning: {
      container: 'bg-[#FFFBEB] border-[#FDE68A] text-[#B45309]',
      icon: <AlertCircle size={20} className="text-[#B45309] shrink-0 mt-0.5" />
    },
    success: {
      container: 'bg-[#F0FDF4] border-[#BBF7D0] text-[#15803D]',
      icon: (
        <div className="w-5 h-5 rounded-full bg-[#16A34A] text-white flex items-center justify-center shrink-0 mt-0.5">
          <Check size={13} className="stroke-[3]" />
        </div>
      )
    },
    info: {
      container: 'bg-[#F0F9FF] border-[#BAE6FD] text-[#0369A1]',
      icon: <Info size={20} className="text-[#0284C7] shrink-0 mt-0.5" />
    }
  };

  const config = configs[type] || configs.info;

  return (
    <div
      className={`border rounded-lg p-4 flex items-start gap-3 shadow-xs transition-all ${config.container} ${className}`}
    >
      {config.icon}
      <div className="flex-1">
        {title && <p className="text-sm font-semibold leading-tight">{title}</p>}
        {message && <p className="text-sm mt-0.5 opacity-90 leading-normal">{message}</p>}
        {children}
      </div>
    </div>
  );
}

