import React, { useState } from 'react';
import { useNavigate, useLocation, Link } from 'react-router';
import { Anchor, Lock, User, Eye, EyeOff, AlertCircle } from 'lucide-react';
import { routes } from '../routes';
import { login, isAuthenticated, getCurrentUser } from '../services/api';
import { getDefaultPathForUser } from '../services/permissions';

const DEMO_ACCOUNTS = [
  { username: 'admin', role: 'Quản trị hệ thống', name: 'Đỗ Hải Nam' },
  { username: 'minhanh', role: 'Nhân viên Kinh doanh', name: 'Nguyễn Minh Anh' },
  { username: 'thuha', role: 'Trưởng phòng Kinh doanh', name: 'Lê Thu Hà' },
  { username: 'quocminh', role: 'Nhân viên Pháp chế', name: 'Phạm Quốc Minh' },
  { username: 'minhhoang', role: 'Nhân viên Khai thác', name: 'Vũ Minh Hoàng' },
  { username: 'quanghuy', role: 'Trưởng phòng Khai thác', name: 'Lê Quang Huy' },
  { username: 'duchung', role: 'Giám đốc', name: 'Hoàng Đức Hùng' },
];

export default function LoginPage() {
  const navigate = useNavigate();
  const location = useLocation();
  const [usernameOrEmail, setUsernameOrEmail] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [loading, setLoading] = useState(false);
  const [errorMessage, setErrorMessage] = useState('');

  // Nếu đã đăng nhập, chuyển hướng ngay về trang chính theo Quyền
  React.useEffect(() => {
    if (isAuthenticated()) {
      const current = getCurrentUser();
      const target = current?.mustChangePassword
        ? '/doi-mat-khau'
        : (location.state?.from || getDefaultPathForUser(routes, current));
      navigate(target, { replace: true });
    }
  }, [navigate, location]);

  const handleSubmit = async (e) => {
    if (e) e.preventDefault();
    if (!usernameOrEmail.trim() || !password) {
      setErrorMessage('Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu.');
      return;
    }

    setLoading(true);
    setErrorMessage('');

    try {
      const payload = await login(usernameOrEmail.trim(), password);
      const target = payload?.mustChangePassword
        ? '/doi-mat-khau'
        : (location.state?.from || getDefaultPathForUser(routes, payload?.user));
      navigate(target, { replace: true });
    } catch (err) {
      setErrorMessage(err.message || 'Đăng nhập không thành công. Vui lòng thử lại.');
    } finally {
      setLoading(false);
    }
  };

  const fillDemoAccount = (username) => {
    setUsernameOrEmail(username);
    setPassword('Admin@123');
    setErrorMessage('');
  };

  return (
    <div className="min-h-screen bg-[#F8FAFC] flex flex-col justify-center py-12 sm:px-6 lg:px-8 font-sans">
      <div className="sm:mx-auto sm:w-full sm:max-w-md text-center">
        <div className="w-12 h-12 bg-[#0F766E] rounded-xl flex items-center justify-center text-white mx-auto shadow-md">
          <Anchor size={26} className="stroke-[2.2]" />
        </div>
        <h2 className="mt-4 text-2xl font-bold tracking-tight text-[#0F172A] font-heading">
          ABC Logistics
        </h2>
        <p className="mt-1 text-sm text-[#475569]">
          Hệ thống Quản lý Hợp đồng & Thanh toán Cước
        </p>
      </div>

      <div className="mt-8 sm:mx-auto sm:w-full sm:max-w-md">
        <div className="bg-white py-8 px-6 shadow-sm border border-[#E2E8F0] rounded-xl sm:px-10">
          <div className="mb-6 border-b border-[#F1F5F9] pb-4">
            <h3 className="text-lg font-semibold text-[#0F172A]">Đăng nhập</h3>
            <p className="text-xs text-[#64748B]">Tài khoản nội bộ nhân viên Công ty ABC</p>
            <p className="mt-1 text-xs text-[#64748B]">
              Khách hàng đăng nhập tại{' '}
              <Link to="/cong-khach-hang/dang-nhap" className="font-semibold text-[#0F766E] hover:underline">
                Cổng khách hàng
              </Link>
              .
            </p>
          </div>

          {errorMessage && (
            <div className="mb-5 p-3.5 rounded-lg bg-[#FEF2F2] border border-[#FECACA] flex items-start gap-2.5 text-xs text-[#B91C1C]">
              <AlertCircle size={17} className="shrink-0 mt-0.5 text-[#DC2626]" />
              <div className="leading-relaxed">{errorMessage}</div>
            </div>
          )}

          <form onSubmit={handleSubmit} className="space-y-4">
            <div>
              <label className="block text-xs font-medium text-[#334155] mb-1.5">
                Tên đăng nhập hoặc Email
              </label>
              <div className="relative rounded-md shadow-sm">
                <div className="absolute inset-y-0 left-0 pl-3 flex items-center pointer-events-none text-[#94A3B8]">
                  <User size={16} />
                </div>
                <input
                  type="text"
                  required
                  value={usernameOrEmail}
                  onChange={(e) => setUsernameOrEmail(e.target.value)}
                  placeholder="admin hoặc minhanh@abc.local"
                  className="block w-full pl-9 pr-3 py-2 border border-[#CBD5E1] rounded-lg text-sm text-[#0F172A] placeholder-[#94A3B8] focus:outline-none focus:ring-2 focus:ring-[#0F766E] focus:border-transparent transition-colors"
                />
              </div>
            </div>

            <div>
              <label className="block text-xs font-medium text-[#334155] mb-1.5">
                Mật khẩu
              </label>
              <div className="relative rounded-md shadow-sm">
                <div className="absolute inset-y-0 left-0 pl-3 flex items-center pointer-events-none text-[#94A3B8]">
                  <Lock size={16} />
                </div>
                <input
                  type={showPassword ? 'text' : 'password'}
                  required
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  placeholder="••••••••"
                  className="block w-full pl-9 pr-10 py-2 border border-[#CBD5E1] rounded-lg text-sm text-[#0F172A] placeholder-[#94A3B8] focus:outline-none focus:ring-2 focus:ring-[#0F766E] focus:border-transparent transition-colors"
                />
                <button
                  type="button"
                  onClick={() => setShowPassword(!showPassword)}
                  className="absolute inset-y-0 right-0 pr-3 flex items-center text-[#94A3B8] hover:text-[#475569]"
                >
                  {showPassword ? <EyeOff size={16} /> : <Eye size={16} />}
                </button>
              </div>
            </div>

            <div className="pt-2">
              <button
                type="submit"
                disabled={loading}
                className="w-full flex justify-center py-2.5 px-4 border border-transparent rounded-lg shadow-sm text-sm font-semibold text-white bg-[#0F766E] hover:bg-[#0D655E] focus:outline-none focus:ring-2 focus:ring-offset-2 focus:ring-[#0F766E] disabled:opacity-50 transition-colors"
              >
                {loading ? 'Đang xác thực...' : 'Đăng nhập'}
              </button>
            </div>
          </form>

          {/* Hỗ trợ điền nhanh tài khoản demo */}
          <div className="mt-6 pt-5 border-t border-[#F1F5F9]">
            <p className="text-xs font-medium text-[#64748B] mb-2.5">
              Tài khoản mẫu thử nghiệm (Mật khẩu: Admin@123):
            </p>
            <div className="grid grid-cols-1 gap-1.5">
              {DEMO_ACCOUNTS.map((acc) => (
                <button
                  key={acc.username}
                  type="button"
                  onClick={() => fillDemoAccount(acc.username)}
                  className="flex items-center justify-between text-left px-2.5 py-1.5 rounded-md text-xs bg-[#F8FAFC] hover:bg-[#F1F5F9] border border-[#E2E8F0] transition-colors"
                >
                  <span className="font-semibold text-[#0F172A]">{acc.name}</span>
                  <span className="text-[#64748B]">
                    {acc.username} · {acc.role}
                  </span>
                </button>
              ))}
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}
