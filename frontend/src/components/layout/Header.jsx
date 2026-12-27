import React from 'react';
import { matchPath, useLocation } from 'react-router';
import { Bell, ChevronRight } from 'lucide-react';
import { routes } from '../../routes';
import { showToast } from '../../services/feedback';

export default function Header() {
  const { pathname } = useLocation();
  const current = routes.find((route) => matchPath({ path: route.path, end: true }, pathname))
    ?? routes.find((route) => pathname.startsWith(route.path));

  return (
    <header className="h-16 bg-white border-b border-[#E2E8F0] flex items-center justify-between px-8 sticky top-0 z-20 select-none">
      {/* Breadcrumb lấy từ src/routes.jsx: section › label */}
      <div className="flex items-center text-sm">
        {current && (
          <>
            <span className="text-[#475569]">{current.section}</span>
            <ChevronRight size={15} className="mx-2 text-[#94A3B8]" />
            <span className="font-semibold text-[#0F172A]">{current.label}</span>
          </>
        )}
      </div>

      {/* Right User Bar */}
      <div className="flex items-center gap-5 text-sm">
        <button
          type="button"
          className="text-[#475569] hover:text-[#0F172A] font-medium transition-colors"
          onClick={() => showToast({ type: 'info', title: 'Đang hiển thị ngôn ngữ: Tiếng Việt' })}
        >
          Tiếng Việt
        </button>

        <button
          type="button"
          title="Thông báo"
          className="text-[#475569] hover:text-[#0F172A] relative p-1 transition-colors"
          onClick={() => showToast({ type: 'info', title: 'Chưa có màn hình thông báo' })}
        >
          <Bell size={19} />
        </button>
      </div>
    </header>
  );
}
