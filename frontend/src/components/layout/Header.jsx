import React from 'react';
import { Bell, ChevronRight } from 'lucide-react';
import DevUserSwitcher from './DevUserSwitcher';

export default function Header({ activeModule, breadcrumbDetail }) {
  const moduleName = activeModule === 'customers' ? 'Khách hàng' : 'Hợp đồng';

  return (
    <header className="h-16 bg-white border-b border-[#E2E8F0] flex items-center justify-between px-8 sticky top-0 z-20 select-none">
      {/* Breadcrumb Navigation */}
      <div className="flex items-center text-sm">
        <span className="text-[#475569]">Kinh doanh</span>
        <ChevronRight size={15} className="mx-2 text-[#94A3B8]" />
        <span className={`font-semibold ${breadcrumbDetail ? 'text-[#475569]' : 'text-[#0F172A]'}`}>
          {moduleName}
        </span>
        {breadcrumbDetail && (
          <>
            <ChevronRight size={15} className="mx-2 text-[#94A3B8]" />
            <span className="font-semibold text-[#0F172A]">{breadcrumbDetail}</span>
          </>
        )}
      </div>

      {/* Right User Bar */}
      <div className="flex items-center gap-5 text-sm">
        <DevUserSwitcher />

        <button
          type="button"
          className="text-[#475569] hover:text-[#0F172A] font-medium transition-colors"
          onClick={() => alert('Đang hiển thị ngôn ngữ: Tiếng Việt')}
        >
          Tiếng Việt
        </button>

        <button 
          type="button"
          title="Thông báo"
          className="text-[#475569] hover:text-[#0F172A] relative p-1 transition-colors"
          onClick={() => alert('Bạn có 1 thông báo công nợ và phê duyệt mới.')}
        >
          <Bell size={19} />
          <span className="absolute top-1 right-1 w-2 h-2 bg-[#EF4444] rounded-full border border-white" />
        </button>
      </div>
    </header>
  );
}

