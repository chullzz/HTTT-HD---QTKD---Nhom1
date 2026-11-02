import React from 'react';

export default function Card({ 
  title, 
  subtitle, 
  headerAction,
  children, 
  className = '',
  bodyClassName = 'p-6',
  headerClassName = 'px-6 py-4'
}) {
  return (
    <div className={`bg-white border border-[#E2E8F0] rounded-lg shadow-sm overflow-hidden ${className}`}>
      {(title || subtitle || headerAction) && (
        <div className={`border-b border-[#E2E8F0] flex items-center justify-between ${headerClassName}`}>
          <div>
            {title && (
              <h2 className="text-base font-heading font-bold text-[#0F172A] leading-tight">
                {title}
              </h2>
            )}
            {subtitle && (
              <p className="text-xs text-[#475569] mt-0.5">
                {subtitle}
              </p>
            )}
          </div>
          {headerAction && <div>{headerAction}</div>}
        </div>
      )}
      <div className={bodyClassName}>
        {children}
      </div>
    </div>
  );
}

