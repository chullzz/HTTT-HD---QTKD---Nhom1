import React, { useState } from 'react';
import { useNavigate } from 'react-router';
import { KeyRound, ShieldCheck } from 'lucide-react';
import Card from '../components/ui/Card';
import InputField from '../components/ui/InputField';
import Button from '../components/ui/Button';
import AlertBanner from '../components/ui/AlertBanner';
import { changePassword, getCurrentUser, setAuthSession } from '../services/api';
import { getDefaultPathForUser } from '../services/permissions';
import useAuthUser from '../hooks/useAuthUser';
import { routes } from '../routes';

// UC-24 / PB-26: Người dùng tự đổi mật khẩu. Khi đang dùng mật khẩu tạm, backend chỉ cho
// gọi API đổi mật khẩu, đăng xuất hoặc xem thông tin phiên cho tới khi đổi xong.
const PASSWORD_RULE = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z0-9]).{8,100}$/;
const PASSWORD_HINT = 'Ít nhất 8 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt.';

const EMPTY_FORM = { currentPassword: '', newPassword: '', confirmPassword: '' };

export default function ChangePasswordPage() {
  const navigate = useNavigate();
  const { user: currentUser } = useAuthUser();
  const [form, setForm] = useState({ ...EMPTY_FORM });
  const [errors, setErrors] = useState({});
  const [message, setMessage] = useState('');
  const [success, setSuccess] = useState('');
  const [submitting, setSubmitting] = useState(false);

  const change = (event) => {
    const { name, value } = event.target;
    setForm((previous) => ({ ...previous, [name]: value }));
    setErrors((previous) => ({ ...previous, [name]: null }));
    setMessage('');
    setSuccess('');
  };

  const submit = async (event) => {
    event.preventDefault();
    if (submitting) return;

    const nextErrors = {};
    if (!form.currentPassword) {
      nextErrors.currentPassword = 'Vui lòng nhập mật khẩu hiện tại.';
    }
    if (!form.newPassword) {
      nextErrors.newPassword = 'Vui lòng nhập mật khẩu mới.';
    } else if (!PASSWORD_RULE.test(form.newPassword)) {
      nextErrors.newPassword = PASSWORD_HINT;
    } else if (form.newPassword === form.currentPassword) {
      nextErrors.newPassword = 'Mật khẩu mới phải khác mật khẩu hiện tại.';
    }
    if (!form.confirmPassword) {
      nextErrors.confirmPassword = 'Vui lòng nhập lại mật khẩu mới.';
    } else if (form.confirmPassword !== form.newPassword) {
      nextErrors.confirmPassword = 'Mật khẩu nhập lại không khớp.';
    }

    if (Object.keys(nextErrors).length > 0) {
      setErrors(nextErrors);
      return;
    }

    setSubmitting(true);
    setMessage('');
    setSuccess('');
    setErrors({});
    try {
      const result = await changePassword(form.currentPassword, form.newPassword, form.confirmPassword);
      setAuthSession({ user: { ...currentUser, mustChangePassword: false } });
      setForm({ ...EMPTY_FORM });
      setSuccess(result?.message ?? 'Đổi mật khẩu thành công.');
    } catch (error) {
      setMessage(error.message);
      setErrors(error.errors ?? {});
    } finally {
      setSubmitting(false);
    }
  };

  const goToWork = () => navigate(getDefaultPathForUser(routes, getCurrentUser()), { replace: true });

  return (
    <div className="space-y-6 max-w-2xl">
      <div>
        <h1 className="text-2xl font-heading font-bold text-[#0F172A] tracking-tight">Đổi mật khẩu</h1>
        <p className="text-sm text-[#475569] mt-1">
          Mật khẩu mới được lưu ở dạng băm; các phiên đăng nhập khác của tài khoản sẽ bị đăng xuất.
        </p>
      </div>

      {currentUser?.mustChangePassword && (
        <AlertBanner
          type="warning"
          title="Bạn đang dùng mật khẩu tạm"
          message="Cần đổi mật khẩu trước khi sử dụng các chức năng khác của hệ thống."
        />
      )}

      {message && <AlertBanner type="error" title="Chưa thể đổi mật khẩu" message={message} />}

      {success && (
        <AlertBanner type="success" title={success}>
          <div className="mt-2">
            <Button size="sm" onClick={goToWork}>
              Về trang làm việc
            </Button>
          </div>
        </AlertBanner>
      )}

      <Card>
        <form onSubmit={submit} className="space-y-4" noValidate>
          <InputField
            name="currentPassword"
            label="Mật khẩu hiện tại"
            type="password"
            required
            value={form.currentPassword}
            onChange={change}
            error={errors.currentPassword}
          />
          <InputField
            name="newPassword"
            label="Mật khẩu mới"
            type="password"
            required
            helperText={PASSWORD_HINT}
            value={form.newPassword}
            onChange={change}
            error={errors.newPassword}
          />
          <InputField
            name="confirmPassword"
            label="Nhập lại mật khẩu mới"
            type="password"
            required
            value={form.confirmPassword}
            onChange={change}
            error={errors.confirmPassword}
          />

          <div className="flex flex-col gap-3 border-t border-[#F1F5F9] pt-4 sm:flex-row sm:items-center sm:justify-between">
            <p className="flex items-center gap-1.5 text-xs text-[#64748B]">
              <ShieldCheck size={14} />
              Không dùng lại mật khẩu cũ hoặc mật khẩu tạm.
            </p>
            <Button type="submit" icon={KeyRound} disabled={submitting}>
              {submitting ? 'Đang lưu...' : 'Lưu mật khẩu mới'}
            </Button>
          </div>
        </form>
      </Card>
    </div>
  );
}
