import React from 'react';
import { 
  Anchor, 
  Building2, 
  FileText, 
  HelpCircle, 
  LogOut 
} from 'lucide-react';

export default function Sidebar({ activeModule, onSelectModule }) {
  return (
    <aside className="w-[260px] bg-white border-r border-[#E2E8F0] flex flex-col h-screen fixed top-0 left-0 z-30 select-none">
      {/* Brand Header */}
      <div className="h-16 flex items-center px-6 border-b border-[#E2E8F0]">
        <div className="w-9 h-9 bg-[#0F766E] rounded-md flex items-center justify-center text-white mr-3 shrink-0 shadow-sm">
          <Anchor size={20} className="stroke-[2.2]" />
        </div>
        <div className="overflow-hidden">
          <h1 className="font-heading font-bold text-[#0F172A] leading-tight text-base tracking-tight truncate">
            ABC Logsitics
          </h1>
          <p className="text-xs text-[#475569] truncate">Freight Settlement</p>
        </div>
      </div>

      {/* Navigation Links */}
      <nav className="flex-1 py-4 px-3 flex flex-col gap-1 overflow-y-auto">
        <p className="px-3 text-xs font-semibold text-[#64748B] mb-2 uppercase tracking-wider">
          Không gian kinh doanh
        </p>

        {/* Khách hàng */}
        <button
          type="button"
          onClick={() => onSelectModule('customers')}
          className={`w-full flex items-center justify-between px-3 py-2.5 rounded-md text-sm transition-colors text-left ${
            activeModule === 'customers'
              ? 'font-semibold text-[#0F766E] bg-[#F0FDFA]'
              : 'font-medium text-[#475569] hover:bg-[#F1F5F9] hover:text-[#0F172A]'
          }`}
        >
          <div className="flex items-center">
            <Building2 
              size={18} 
              className={`mr-3 shrink-0 ${
                activeModule === 'customers' ? 'text-[#0F766E]' : 'text-[#64748B]'
              }`} 
            />
            <span>Khách hàng</span>
          </div>
          {activeModule === 'customers' && (
            <span className="w-1.5 h-1.5 rounded-full bg-[#0F766E] shrink-0" />
          )}
        </button>

        {/* Hợp đồng */}
        <button
          type="button"
          onClick={() => onSelectModule('contracts')}
          className={`w-full flex items-center justify-between px-3 py-2.5 rounded-md text-sm transition-colors text-left ${
            activeModule === 'contracts'
              ? 'font-semibold text-[#0F766E] bg-[#F0FDFA]'
              : 'font-medium text-[#475569] hover:bg-[#F1F5F9] hover:text-[#0F172A]'
          }`}
        >
          <div className="flex items-center">
            <FileText 
              size={18} 
              className={`mr-3 shrink-0 ${
                activeModule === 'contracts' ? 'text-[#0F766E]' : 'text-[#64748B]'
              }`} 
            />
            <span>Hợp đồng</span>
          </div>
          {activeModule === 'contracts' && (
            <span className="w-1.5 h-1.5 rounded-full bg-[#0F766E] shrink-0" />
          )}
        </button>
      </nav>

      {/* User Footer Anchor */}
      <div className="border-t border-[#E2E8F0] p-4 flex flex-col gap-2 bg-white">
        <button 
          type="button"
          onClick={() => alert('Trung tâm hỗ trợ nghiệp vụ Freight Settlement')}
          className="flex items-center text-sm text-[#475569] hover:text-[#0F172A] px-2 py-1.5 rounded transition-colors"
        >
          <HelpCircle size={17} className="mr-2.5 text-[#64748B]" />
          <span>Trung tâm hỗ trợ</span>
        </button>

        <div className="flex items-center justify-between pt-2 border-t border-[#F1F5F9]">
          <div className="flex items-center gap-3">
            <div className="w-9 h-9 rounded bg-[#F1F5F9] border border-[#E2E8F0] flex items-center justify-center text-[#0F766E] font-bold text-xs tracking-wider">
              MA
            </div>
            <div className="min-w-0">
              <p className="text-sm font-semibold text-[#0F172A] leading-tight truncate">
                Nguyễn Minh Anh
              </p>
              <p className="text-xs text-[#475569] truncate">
                Nhân viên Kinh doanh
              </p>
            </div>
          </div>
          <button 
            type="button"
            title="Đăng xuất"
            onClick={() => alert('Tài khoản: Nguyễn Minh Anh (Nhân viên Kinh doanh)')}
            className="p-1.5 text-[#64748B] hover:text-[#0F172A] hover:bg-[#F1F5F9] rounded transition-colors"
          >
            <LogOut size={17} />
          </button>
        </div>
      </div>
    </aside>
  );
}

