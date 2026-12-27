import React, { useState } from 'react';
import { Link, useLocation } from 'react-router';
import { Anchor, FileText, Inbox, LayoutDashboard, LogOut, PackageCheck, Receipt, Tags, UserRound, Wallet } from 'lucide-react';
import { customerLogout, getCustomerAccount, isCustomerAuthenticated } from '../../services/customerApi';
import { confirmDialog } from '../../services/feedback';

/**
 * Khung chung của Cổng khách hàng: tách khỏi khung ứng dụng nội bộ (sidebar nhân viên).
 * Chỉ dùng cho khách hàng, không hiển thị Phòng ban/Vai trò.
 */
export default function CustomerPortalLayout({ title, subtitle, children }) {
  const location = useLocation();
  const account = getCustomerAccount();
  const authenticated = isCustomerAuthenticated();
  const [loggingOut, setLoggingOut] = useState(false);

  const logout = async () => {
    if (loggingOut) return;
    const confirmed = await confirmDialog({
      title: 'Đăng xuất?',
      message: 'Quý khách có chắc chắn muốn đăng xuất khỏi Cổng khách hàng?',
      confirmLabel: 'Đăng xuất',
    });
    if (!confirmed) return;
    setLoggingOut(true);
    await customerLogout();
    window.location.href = '/cong-khach-hang/dang-nhap';
  };

  return (
    <div className="min-h-screen bg-[#F8FAFC] font-sans">
      <header className="bg-white border-b border-[#E2E8F0]">
        <div className="mx-auto max-w-7xl px-4 py-3 flex flex-wrap items-center justify-between gap-3">
          <Link to="/cong-khach-hang" className="flex items-center gap-2.5 shrink-0">
            <div className="w-9 h-9 bg-[#0F766E] rounded-lg flex items-center justify-center text-white">
              <Anchor size={20} className="stroke-[2.2]" />
            </div>
            <div>
              <p className="text-sm font-bold text-[#0F172A] font-heading leading-tight">ABC Logistics</p>
              <p className="text-xs text-[#64748B] leading-tight">Cổng khách hàng</p>
            </div>
          </Link>

          <nav className="flex flex-wrap items-center gap-1.5 text-sm">
            {authenticated ? (
              <>
                <Link
                  to="/cong-khach-hang"
                  className={`inline-flex items-center gap-1.5 px-2.5 py-2 rounded whitespace-nowrap transition-colors ${
                    location.pathname === '/cong-khach-hang'
                      ? 'bg-[#F0FDFA] text-[#0F766E] font-semibold'
                      : 'text-[#475569] hover:bg-[#F1F5F9] hover:text-[#0F172A]'
                  }`}
                >
                  <LayoutDashboard size={15} />
                  Trang của tôi
                </Link>
                <Link
                  to="/cong-khach-hang/ho-so-cho-xu-ly"
                  className={`inline-flex items-center gap-1.5 px-2.5 py-2 rounded whitespace-nowrap transition-colors ${
                    location.pathname.startsWith('/cong-khach-hang/ho-so-cho-xu-ly')
                      ? 'bg-[#F0FDFA] text-[#0F766E] font-semibold'
                      : 'text-[#475569] hover:bg-[#F1F5F9] hover:text-[#0F172A]'
                  }`}
                >
                  <Inbox size={15} />
                  Hồ sơ chờ xử lý
                </Link>
                <Link
                  to="/cong-khach-hang/hop-dong"
                  className={`inline-flex items-center gap-1.5 px-2.5 py-2 rounded whitespace-nowrap transition-colors ${
                    location.pathname.startsWith('/cong-khach-hang/hop-dong')
                      ? 'bg-[#F0FDFA] text-[#0F766E] font-semibold'
                      : 'text-[#475569] hover:bg-[#F1F5F9] hover:text-[#0F172A]'
                  }`}
                >
                  <FileText size={15} />
                  Hợp đồng
                </Link>
                <Link
                  to="/cong-khach-hang/bang-gia"
                  className={`inline-flex items-center gap-1.5 px-2.5 py-2 rounded whitespace-nowrap transition-colors ${
                    location.pathname.startsWith('/cong-khach-hang/bang-gia')
                      ? 'bg-[#F0FDFA] text-[#0F766E] font-semibold'
                      : 'text-[#475569] hover:bg-[#F1F5F9] hover:text-[#0F172A]'
                  }`}
                >
                  <Tags size={15} />
                  Bảng giá
                </Link>
                <Link
                  to="/cong-khach-hang/san-luong"
                  className={`inline-flex items-center gap-1.5 px-2.5 py-2 rounded whitespace-nowrap transition-colors ${
                    location.pathname.startsWith('/cong-khach-hang/san-luong')
                      ? 'bg-[#F0FDFA] text-[#0F766E] font-semibold'
                      : 'text-[#475569] hover:bg-[#F1F5F9] hover:text-[#0F172A]'
                  }`}
                >
                  <PackageCheck size={15} />
                  Sản lượng
                </Link>
                <Link
                  to="/cong-khach-hang/bang-thanh-toan"
                  className={`inline-flex items-center gap-1.5 px-2.5 py-2 rounded whitespace-nowrap transition-colors ${
                    location.pathname.startsWith('/cong-khach-hang/bang-thanh-toan')
                      ? 'bg-[#F0FDFA] text-[#0F766E] font-semibold'
                      : 'text-[#475569] hover:bg-[#F1F5F9] hover:text-[#0F172A]'
                  }`}
                >
                  <Receipt size={15} />
                  Bảng thanh toán
                </Link>
                <Link
                  to="/cong-khach-hang/cong-no"
                  className={`inline-flex items-center gap-1.5 px-2.5 py-2 rounded whitespace-nowrap transition-colors ${
                    location.pathname.startsWith('/cong-khach-hang/cong-no')
                      ? 'bg-[#F0FDFA] text-[#0F766E] font-semibold'
                      : 'text-[#475569] hover:bg-[#F1F5F9] hover:text-[#0F172A]'
                  }`}
                >
                  <Wallet size={15} />
                  Công nợ
                </Link>
                <span className="hidden lg:inline-flex items-center gap-1.5 pl-2 border-l border-[#E2E8F0] text-[#475569] whitespace-nowrap">
                  <UserRound size={15} />
                  {account?.contactName ?? account?.email}
                </span>
                <button
                  type="button"
                  disabled={loggingOut}
                  onClick={logout}
                  className="inline-flex items-center gap-1.5 px-2.5 py-2 rounded whitespace-nowrap text-[#475569] hover:bg-[#F1F5F9] hover:text-[#0F172A] disabled:opacity-50 transition-colors"
                >
                  <LogOut size={15} />
                  Đăng xuất
                </button>
              </>
            ) : (
              <>
                <Link
                  to="/cong-khach-hang/dang-nhap"
                  className={`px-3 py-2 rounded transition-colors ${
                    location.pathname === '/cong-khach-hang/dang-nhap'
                      ? 'bg-[#F1F5F9] text-[#0F172A] font-semibold'
                      : 'text-[#475569] hover:bg-[#F1F5F9]'
                  }`}
                >
                  Đăng nhập
                </Link>
                <Link
                  to="/cong-khach-hang/dang-ky"
                  className="px-3 py-2 rounded bg-[#0F766E] text-white font-semibold hover:bg-[#115E59] transition-colors"
                >
                  Đăng ký
                </Link>
              </>
            )}
          </nav>
        </div>
      </header>

      <main className="mx-auto max-w-6xl px-4 py-8">
        {(title || subtitle) && (
          <div className="mb-6">
            {title && <h1 className="text-xl font-heading font-bold text-[#0F172A]">{title}</h1>}
            {subtitle && <p className="text-sm text-[#475569] mt-1">{subtitle}</p>}
          </div>
        )}
        {children}
      </main>
    </div>
  );
}
