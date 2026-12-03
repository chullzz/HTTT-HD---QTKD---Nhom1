import React, { useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router';
import CustomerPortalLayout from '../../components/customer-portal/CustomerPortalLayout';
import Card from '../../components/ui/Card';
import InputField from '../../components/ui/InputField';
import Button from '../../components/ui/Button';
import AlertBanner from '../../components/ui/AlertBanner';
import { customerLogin, resendActivationEmail } from '../../services/customerApi';

// UC-07.2 nhánh khách hàng: lối vào riêng của Cổng khách hàng.
export default function CustomerLoginPage() {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const redirectParam = searchParams.get('redirect');
  const redirectTarget = redirectParam && redirectParam.startsWith('/cong-khach-hang')
    ? redirectParam
    : '/cong-khach-hang';
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState(null);
  const [resending, setResending] = useState(false);
  const [notice, setNotice] = useState('');

  const submit = async (event) => {
    event.preventDefault();
    if (loading) return;

    if (!email.trim() || !password) {
      setError({ message: 'Vui lòng nhập email và mật khẩu.' });
      return;
    }

    setLoading(true);
    setError(null);
    setNotice('');
    try {
      await customerLogin(email.trim(), password);
      navigate(redirectTarget, { replace: true });
    } catch (loginError) {
      setError({
        message: loginError.message,
        code: loginError.payload?.code,
      });
    } finally {
      setLoading(false);
    }
  };

  const resend = async () => {
    setResending(true);
    setError(null);
    setNotice('');
    try {
      const result = await resendActivationEmail(email.trim());
      setNotice(
        result.activationUrl
          ? `Đã gửi lại email kích hoạt. Đường dẫn thử nghiệm: ${result.activationUrl}`
          : 'Đã gửi lại email kích hoạt. Vui lòng kiểm tra hộp thư.'
      );
    } catch (resendError) {
      setError({ message: resendError.message });
    } finally {
      setResending(false);
    }
  };

  return (
    <CustomerPortalLayout>
      <div className="mx-auto max-w-md">
        <div className="mb-6 text-center">
          <h1 className="text-xl font-heading font-bold text-[#0F172A]">Đăng nhập Cổng khách hàng</h1>
          <p className="mt-1 text-sm text-[#475569]">
            Dành cho Tài khoản khách hàng. Nhân viên nội bộ đăng nhập tại{' '}
            <Link to="/login" className="font-semibold text-[#0F766E] hover:underline">
              trang đăng nhập nhân viên
            </Link>
            .
          </p>
        </div>

        <Card>
          {error && <AlertBanner type="error" title={error.message} className="mb-4" />}
          {notice && <AlertBanner type="success" title={notice} className="mb-4" />}

          <form noValidate onSubmit={submit} className="space-y-4">
            <InputField
              label="Email"
              type="email"
              required
              value={email}
              onChange={(event) => setEmail(event.target.value)}
              placeholder="doanh-nghiep@example.com"
            />
            <InputField
              label="Mật khẩu"
              type="password"
              required
              value={password}
              onChange={(event) => setPassword(event.target.value)}
              placeholder="••••••••"
            />

            <Button type="submit" className="w-full" disabled={loading}>
              {loading ? 'Đang xác thực...' : 'Đăng nhập'}
            </Button>
          </form>

          {error?.code === 'customer_account.pending_verification' && (
            <div className="mt-4 rounded-lg border border-[#FDE68A] bg-[#FFFBEB] p-3">
              <p className="text-xs text-[#B45309]">
                Tài khoản chưa xác thực email. Bấm nút bên dưới để nhận lại đường dẫn kích hoạt.
              </p>
              <Button
                variant="secondary"
                size="sm"
                className="mt-2"
                disabled={resending || !email.trim()}
                onClick={resend}
              >
                {resending ? 'Đang gửi...' : 'Gửi lại email kích hoạt'}
              </Button>
            </div>
          )}

          <p className="mt-5 text-center text-xs text-[#64748B]">
            Chưa có tài khoản?{' '}
            <Link to="/cong-khach-hang/dang-ky" className="font-semibold text-[#0F766E] hover:underline">
              Đăng ký tài khoản khách hàng
            </Link>
          </p>
        </Card>
      </div>
    </CustomerPortalLayout>
  );
}
