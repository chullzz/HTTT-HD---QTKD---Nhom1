import React from 'react';
import { NavLink, useNavigate } from 'react-router';
import { Anchor, HelpCircle, KeyRound, LogOut } from 'lucide-react';
import { routes } from '../../routes';
import useAuthUser from '../../hooks/useAuthUser';
import { logout } from '../../services/api';
import { confirmDialog, showToast } from '../../services/feedback';
import { getVisibleRoutes } from '../../services/permissions';

function initials(fullName) {
  if (!fullName) return 'U';
  const words = fullName.trim().split(/\s+/);
  return (words.length > 1 ? words[words.length - 2][0] + words[words.length - 1][0] : words[0][0]).toUpperCase();
}

export default function Sidebar() {
  const { user: currentUser } = useAuthUser();
  const navigate = useNavigate();

  const visibleRoutes = getVisibleRoutes(routes, currentUser);
  const sections = [...new Set(visibleRoutes.map((route) => route.section))];

  const handleLogout = async () => {
    const confirmed = await confirmDialog({
      title: 'Đăng xuất?',
      message: 'Bạn có chắc chắn muốn đăng xuất khỏi hệ thống?',
      confirmLabel: 'Đăng xuất',
    });
    if (confirmed) await logout();
  };

  return (
    <aside className="w-[260px] bg-white border-r border-[#E2E8F0] flex flex-col h-screen fixed top-0 left-0 z-30 select-none">
      {/* Brand Header */}
      <div className="h-16 flex items-center px-6 border-b border-[#E2E8F0]">
        <div className="w-9 h-9 bg-[#0F766E] rounded-md flex items-center justify-center text-white mr-3 shrink-0 shadow-sm">
          <Anchor size={20} className="stroke-[2.2]" />
        </div>
        <div className="overflow-hidden">
          <h1 className="font-heading font-bold text-[#0F172A] leading-tight text-base tracking-tight truncate">
            ABC Logistics
          </h1>
          <p className="text-xs text-[#475569] truncate">Freight Settlement</p>
        </div>
      </div>

      {/* Navigation Links */}
      <nav className="flex-1 py-4 px-3 flex flex-col gap-1 overflow-y-auto">
        {sections.map((section) => (
          <div key={section} className="flex flex-col gap-1 mb-3">
            <p className="px-3 text-xs font-semibold text-[#64748B] mb-2 uppercase tracking-wider">{section}</p>
            {visibleRoutes
              .filter((route) => route.section === section)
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

      {/* User Footer Anchor: Thông tin người dùng đăng nhập & Nút đăng xuất (TASK-24, PB-07) */}
      <div className="border-t border-[#E2E8F0] p-4 flex flex-col gap-3 bg-white">
        <button
          type="button"
          onClick={() => showToast({ type: 'info', title: 'Trung tâm hỗ trợ nghiệp vụ Freight Settlement' })}
          className="flex items-center text-sm text-[#475569] hover:text-[#0F172A] px-2 py-1 rounded transition-colors"
        >
          <HelpCircle size={17} className="mr-2.5 text-[#64748B]" />
          <span>Trung tâm hỗ trợ</span>
        </button>

        <div className="pt-2 border-t border-[#F1F5F9]">
          {currentUser ? (
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2.5 min-w-0">
                <div className="w-9 h-9 rounded-lg bg-[#F0FDFA] border border-[#CCFBF1] flex items-center justify-center text-[#0F766E] font-bold text-xs tracking-wider shrink-0">
                  {initials(currentUser.fullName)}
                </div>
                <div className="min-w-0">
                  <p className="text-sm font-semibold text-[#0F172A] leading-tight truncate">
                    {currentUser.fullName}
                  </p>
                  <p className="text-xs text-[#64748B] truncate">
                    {currentUser.roleName || currentUser.roleCode}
                  </p>
                </div>
              </div>
              <div className="flex items-center gap-1 shrink-0">
                <button
                  type="button"
                  onClick={() => navigate('/doi-mat-khau')}
                  title="Đổi mật khẩu"
                  className="p-1.5 rounded-md text-[#64748B] hover:text-[#0F766E] hover:bg-[#F0FDFA] transition-colors"
                >
                  <KeyRound size={17} />
                </button>
                <button
                  type="button"
                  onClick={handleLogout}
                  title="Đăng xuất"
                  className="p-1.5 rounded-md text-[#64748B] hover:text-[#DC2626] hover:bg-[#FEF2F2] transition-colors"
                >
                  <LogOut size={17} />
                </button>
              </div>
            </div>
          ) : (
            <button
              type="button"
              onClick={() => navigate('/login')}
              className="w-full flex items-center justify-center py-2 px-3 text-xs font-semibold text-[#0F766E] bg-[#F0FDFA] rounded-md hover:bg-[#CCFBF1] transition-colors"
            >
              Đăng nhập
            </button>
          )}
        </div>
      </div>
    </aside>
  );
}
