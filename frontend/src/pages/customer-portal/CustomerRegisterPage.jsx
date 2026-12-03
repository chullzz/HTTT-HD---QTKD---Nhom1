import React, { useState } from 'react';
import { Link } from 'react-router';
import { CheckCircle2 } from 'lucide-react';
import CustomerPortalLayout from '../../components/customer-portal/CustomerPortalLayout';
import Card from '../../components/ui/Card';
import InputField from '../../components/ui/InputField';
import Button from '../../components/ui/Button';
import AlertBanner from '../../components/ui/AlertBanner';
import { registerCustomerAccount, resendActivationEmail } from '../../services/customerApi';

// UC-07.1: Khách hàng tự đăng ký Tài khoản khách hàng.
const EMPTY_FORM = {
  email: '',
  password: '',
  confirmPassword: '',
  companyName: '',
  taxCode: '',
  phone: '',
  contactName: '',
};

const FIELDS = [
  { name: 'companyName', label: 'Tên công ty', required: true, wide: true, maxLength: 255 },
  { name: 'taxCode', label: 'Mã số thuế', required: true, helperText: '10 chữ số hoặc 10 số-3 số cho đơn vị phụ thuộc.' },
  { name: 'phone', label: 'Số điện thoại', type: 'tel', required: true, maxLength: 20 },
  { name: 'contactName', label: 'Họ tên người liên hệ', required: true, wide: true, maxLength: 150 },
  { name: 'email', label: 'Email đăng nhập', type: 'email', required: true, wide: true, maxLength: 255 },
  { name: 'password', label: 'Mật khẩu', type: 'password', required: true, helperText: 'Ít nhất 8 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt.' },
  { name: 'confirmPassword', label: 'Xác nhận mật khẩu', type: 'password', required: true },
];

export default function CustomerRegisterPage() {
  const [form, setForm] = useState({ ...EMPTY_FORM });
  const [errors, setErrors] = useState({});
  const [message, setMessage] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [result, setResult] = useState(null);
  const [resending, setResending] = useState(false);
  const [resendNotice, setResendNotice] = useState('');
  const [resendError, setResendError] = useState('');

  const handleResend = async () => {
    setResending(true);
    setResendNotice('');
    setResendError('');
    try {
      const data = await resendActivationEmail(form.email.trim());
      setResendNotice('Đã gửi lại email kích hoạt. Vui lòng kiểm tra hộp thư.');
      setResult((prev) => (prev ? { ...prev, emailSent: true, activationUrl: data.activationUrl ?? prev.activationUrl } : prev));
    } catch (error) {
      setResendError(error.message);
    } finally {
      setResending(false);
    }
  };

  const change = (event) => {
    const { name, value } = event.target;
    setForm((previous) => ({ ...previous, [name]: value }));
    setErrors((previous) => ({ ...previous, [name]: null }));
    setMessage('');
  };

  const submit = async (event) => {
    event.preventDefault();
    if (submitting) return;

    const missing = {};
    for (const field of FIELDS) {
      if (field.required && !form[field.name].trim()) {
        missing[field.name] = 'Vui lòng nhập thông tin này.';
      }
    }
    if (Object.keys(missing).length > 0) {
      setErrors(missing);
      return;
    }

    setSubmitting(true);
    setMessage('');
    setErrors({});
    try {
      const data = await registerCustomerAccount(form);
      setResult(data);
    } catch (error) {
      setMessage(error.message);
      setErrors(error.errors ?? {});
    } finally {
      setSubmitting(false);
    }
  };

  if (result) {
    return (
      <CustomerPortalLayout
        title="Đăng ký tài khoản"
        subtitle="Tài khoản của Quý khách đã được ghi nhận."
      >
        <div className="max-w-2xl">
          {result.emailSent ? (
            <AlertBanner type="success" title="Đăng ký thành công">
              <p className="text-sm mt-1">
                Tài khoản đang ở trạng thái <strong>Chờ xác thực</strong>. Quý khách vui lòng kiểm tra hộp thư
                email và bấm đường dẫn kích hoạt để hoàn tất.
              </p>
            </AlertBanner>
          ) : (
            <AlertBanner type="error" title="Không gửi được email kích hoạt">
              <p className="text-sm mt-1">
                Tài khoản đã được tạo ở trạng thái <strong>Chờ xác thực</strong> nhưng hệ thống chưa gửi được email
                kích hoạt. Quý khách vui lòng thử gửi lại bên dưới.
              </p>
              <div className="mt-3">
                <Button type="button" variant="secondary" onClick={handleResend} disabled={resending}>
                  {resending ? 'Đang gửi lại...' : 'Gửi lại email kích hoạt'}
                </Button>
              </div>
            </AlertBanner>
          )}

          {resendNotice && <AlertBanner type="success" title={resendNotice} className="mt-4" />}
          {resendError && <AlertBanner type="error" title={resendError} className="mt-4" />}

          {result.activationUrl && (
            <div className="mt-4 rounded-lg border border-[#E2E8F0] bg-white p-4 text-sm">
              <p className="font-semibold text-[#0F172A] mb-1">Đường dẫn kích hoạt (môi trường phát triển)</p>
              <p className="text-[#475569] mb-2">
                Hệ thống chưa gửi email thật. Bấm nút dưới đây để kích hoạt tài khoản đang thử.
              </p>
              <a
                href={result.activationUrl}
                className="inline-flex items-center gap-1.5 text-[#0F766E] font-semibold hover:underline break-all"
              >
                <CheckCircle2 size={16} />
                Kích hoạt tài khoản
              </a>
            </div>
          )}

          <div className="mt-6 flex items-center gap-3">
            <Link
              to="/cong-khach-hang/dang-nhap"
              className="inline-flex h-10 items-center rounded bg-[#0F766E] px-4 text-sm font-semibold text-white hover:bg-[#115E59]"
            >
              Đến trang đăng nhập
            </Link>
            <button
              type="button"
              onClick={() => {
                setResult(null);
                setForm({ ...EMPTY_FORM });
              }}
              className="text-sm text-[#475569] hover:text-[#0F172A]"
            >
              Đăng ký tài khoản khác
            </button>
          </div>
        </div>
      </CustomerPortalLayout>
    );
  }

  return (
    <CustomerPortalLayout
      title="Đăng ký tài khoản khách hàng"
      subtitle="Dành cho người đại diện hoặc người liên hệ của doanh nghiệp đang sử dụng dịch vụ ABC Logistics."
    >
      <div className="max-w-3xl">
        {message && <AlertBanner type="error" title={message} className="mb-4" />}

        <Card>
          <form noValidate onSubmit={submit} className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            {FIELDS.map((field) => (
              <InputField
                key={field.name}
                name={field.name}
                label={field.label}
                type={field.type ?? 'text'}
                required={field.required}
                helperText={field.helperText}
                maxLength={field.maxLength}
                value={form[field.name]}
                onChange={change}
                error={errors[field.name]}
                className={field.wide ? 'sm:col-span-2' : ''}
              />
            ))}

            <div className="sm:col-span-2 flex items-center justify-between gap-3 pt-2">
              <p className="text-xs text-[#64748B]">
                Đã có tài khoản?{' '}
                <Link to="/cong-khach-hang/dang-nhap" className="font-semibold text-[#0F766E] hover:underline">
                  Đăng nhập
                </Link>
              </p>
              <Button type="submit" disabled={submitting}>
                {submitting ? 'Đang gửi...' : 'Đăng ký'}
              </Button>
            </div>
          </form>
        </Card>
      </div>
    </CustomerPortalLayout>
  );
}
