import React from 'react';
import { NavLink } from 'react-router';
import { Anchor, HelpCircle } from 'lucide-react';
import { routes } from '../../routes';
import DevUserSwitcher from './DevUserSwitcher';

// Mục điều hướng lấy từ src/routes.jsx, nhóm theo `section`. Thêm trang không cần sửa file này.
const sections = [...new Set(routes.map((route) => route.section))];

export default function Sidebar() {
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
        {sections.map((section) => (
          <div key={section} className="flex flex-col gap-1 mb-3">
            <p className="px-3 text-xs font-semibold text-[#64748B] mb-2 uppercase tracking-wider">{section}</p>
            {routes
              .filter((route) => route.section === section && !route.hidden)
              .map(({ path, label, icon: Icon }) => (
                <NavLink
                  key={path}
                  to={path}
                  className={({ isActive }) =>
                    `w-full flex items-center justify-between px-3 py-2.5 rounded-md text-sm transition-colors text-left ${
                      isActive
                        ? 'font-semibold text-[#0F766E] bg-[#F0FDFA]'
                        : 'font-medium text-[#475569] hover:bg-[#F1F5F9] hover:text-[#0F172A]'
                    }`
                  }
                >
                  {({ isActive }) => (
                    <>
                      <div className="flex items-center">
                        <Icon size={18} className={`mr-3 shrink-0 ${isActive ? 'text-[#0F766E]' : 'text-[#64748B]'}`} />
                        <span>{label}</span>
                      </div>
                      {isActive && <span className="w-1.5 h-1.5 rounded-full bg-[#0F766E] shrink-0" />}
                    </>
                  )}
                </NavLink>
              ))}
          </div>
        ))}
      </nav>

      {/* User Footer Anchor (DESIGN.md): người dùng hiện tại */}
      <div className="border-t border-[#E2E8F0] p-4 flex flex-col gap-2 bg-white">
        <button
          type="button"
          onClick={() => alert('Trung tâm hỗ trợ nghiệp vụ Freight Settlement')}
          className="flex items-center text-sm text-[#475569] hover:text-[#0F172A] px-2 py-1.5 rounded transition-colors"
        >
          <HelpCircle size={17} className="mr-2.5 text-[#64748B]" />
          <span>Trung tâm hỗ trợ</span>
        </button>

        <div className="pt-2 border-t border-[#F1F5F9]">
          <DevUserSwitcher />
        </div>
      </div>
    </aside>
  );
}
