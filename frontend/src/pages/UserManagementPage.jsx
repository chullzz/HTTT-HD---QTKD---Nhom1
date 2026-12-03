import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Copy, Info, KeyRound, Lock, Pencil, Plus, RefreshCw, Save, Unlock, Users } from 'lucide-react';
import AlertBanner from '../components/ui/AlertBanner';
import Badge from '../components/ui/Badge';
import Button from '../components/ui/Button';
import InputField from '../components/ui/InputField';
import Modal from '../components/ui/Modal';
import useAuthUser from '../hooks/useAuthUser';
import { apiFetch, getUserLockPrecheck, lockUser, resetUserPassword, unlockUser } from '../services/api';
import { PERMISSIONS } from '../services/permissions';
import { ORGANIZATION_LABELS, STATUS_LABELS, STATUS_BADGES, JOB_TITLES } from '../data/userDirectory';

const ENDPOINT = '/api/v1/users';
const EMPTY_FORM = {
  fullName: '', email: '', username: '', phone: '', departmentId: '', roleId: '', jobTitle: ''
};

function errorMessage(error) {
  if (error.status === 401) return 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.';
  if (error.status === 403) return 'Bạn không có quyền xem hoặc thao tác trên danh sách người dùng.';
  return error.payload?.title ?? 'Không thực hiện được thao tác. Vui lòng thử lại.';
}

export default function UserManagementPage() {
  const { user: currentUser, can } = useAuthUser();
  const userId = currentUser?.id ?? null;
  const canManageUsers = can(PERMISSIONS.UserManage);
  const [users, setUsers] = useState([]);
  const [options, setOptions] = useState({ departments: [], roles: [] });
  const [optionsLoading, setOptionsLoading] = useState(true);
  const [optionsError, setOptionsError] = useState('');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [query, setQuery] = useState('');
  const [debouncedQuery, setDebouncedQuery] = useState('');
  const [departmentId, setDepartmentId] = useState('');
  const [status, setStatus] = useState('');
  const [notice, setNotice] = useState('');
  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [form, setForm] = useState({ ...EMPTY_FORM });
  const [errors, setErrors] = useState({});
  const [formMessage, setFormMessage] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [accountAction, setAccountAction] = useState(null); // { type: 'lock' | 'unlock' | 'reset', user }
  const requestId = useRef(0);

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedQuery(query.trim()), query ? 250 : 0);
    return () => clearTimeout(timer);
  }, [query]);

  const loadUsers = useCallback(async () => {
    const current = ++requestId.current;
    setLoading(true);
    setError('');
    const params = new URLSearchParams();
    if (departmentId) params.set('departmentId', departmentId);
    if (status) params.set('status', status);
    if (debouncedQuery) params.set('q', debouncedQuery);
    try {
      const result = await apiFetch(`${ENDPOINT}?${params.toString()}`);
      if (current === requestId.current) setUsers(result);
    } catch (err) {
      if (current === requestId.current) {
        setUsers([]);
        setError(errorMessage(err));
      }
    } finally {
      if (current === requestId.current) setLoading(false);
    }
  }, [departmentId, status, debouncedQuery, userId]);

  useEffect(() => {
    loadUsers();
  }, [loadUsers]);

  useEffect(() => {
    let active = true;
    setOptionsLoading(true);
    setOptionsError('');
    apiFetch(`${ENDPOINT}/options`)
      .then((result) => {
        if (active) setOptions(result);
      })
      .catch((err) => {
        if (active) {
          setOptions({ departments: [], roles: [] });
          setOptionsError(err.status === 403 ? '' : 'Không thể tải danh sách Phòng ban và Vai trò.');
        }
      })
      .finally(() => {
        if (active) setOptionsLoading(false);
      });
    return () => { active = false; };
  }, [userId]);

  function openCreate() {
    setEditing(null);
    setForm({ ...EMPTY_FORM });
    setErrors({});
    setFormMessage('');
    setFormOpen(true);
  }

  function openEdit(user) {
    setEditing(user);
    setForm({
      fullName: user.fullName,
      email: user.email,
      username: user.username ?? '',
      phone: user.phone ?? '',
      departmentId: user.departmentId,
      roleId: user.roleId,
      jobTitle: user.jobTitle ?? ''
    });
    setErrors({});
    setFormMessage('');
    setFormOpen(true);
  }

  function changeField(name, value) {
    setForm((previous) => ({ ...previous, [name]: value }));
    setErrors((previous) => ({ ...previous, [name]: null }));
  }

  async function submit(event) {
    event.preventDefault();
    setSubmitting(true);
    setErrors({});
    setFormMessage('');
    const payload = {
      fullName: form.fullName,
      email: form.email,
      phone: form.phone,
      departmentId: form.departmentId || null,
      roleId: form.roleId || null,
      jobTitle: form.jobTitle
    };
    try {
      if (editing) {
        await apiFetch(`${ENDPOINT}/${editing.id}`, { method: 'PUT', body: JSON.stringify(payload) });
        setNotice(`Đã cập nhật tài khoản ${form.fullName}.`);
      } else {
        await apiFetch(ENDPOINT, { method: 'POST', body: JSON.stringify({ ...payload, username: form.username }) });
        setNotice(`Đã tạo tài khoản ${form.fullName}. Người dùng phải đổi mật khẩu ở lần đăng nhập đầu tiên.`);
      }
      setFormOpen(false);
      await loadUsers();
    } catch (err) {
      if (err.status === 400 && err.payload?.code === 'user.validation_failed') {
        setErrors(Object.fromEntries(Object.entries(err.payload.errors ?? {})
          .map(([name, messages]) => [name, messages.join(' ')])));
        setFormMessage('Vui lòng kiểm tra các thông tin được đánh dấu.');
      } else if (err.status === 409 && err.payload?.code === 'user.email_exists') {
        const msg = errorMessage(err);
        setErrors({ email: msg });
        setFormMessage(msg);
      } else if (err.status === 409 && err.payload?.code === 'user.username_exists') {
        const msg = errorMessage(err);
        setErrors({ username: msg });
        setFormMessage(msg);
      } else {
        setFormMessage(errorMessage(err));
      }
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <div className="space-y-6">
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <h1 className="text-2xl font-heading font-bold text-[#0F172A]">Quản lý người dùng</h1>
          <p className="text-sm text-[#475569] mt-1">
            Tạo và cập nhật tài khoản nhân viên; mỗi người thuộc đúng một Phòng ban và một Vai trò.
          </p>
        </div>
        <div className="flex gap-3">
          <Button variant="secondary" icon={RefreshCw} onClick={loadUsers} disabled={loading}>Làm mới</Button>
          {canManageUsers && (
            <Button
              icon={Plus}
              onClick={openCreate}
              disabled={Boolean(error) || optionsLoading || Boolean(optionsError) || options.departments.length === 0 || options.roles.length === 0}
              title={optionsLoading ? 'Đang tải danh sách Phòng ban và Vai trò...' : (optionsError || undefined)}
            >
              Thêm người dùng
            </Button>
          )}
        </div>
      </div>

      {error && <AlertBanner type="error" title="Chưa thể xem danh sách người dùng" message={error} />}
      {!error && optionsError && <AlertBanner type="error" title="Chưa thể tải dữ liệu biểu mẫu" message={optionsError} />}
      {notice && <AlertBanner type="success" title="Đã lưu thay đổi" message={notice} />}

      <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 grid grid-cols-1 md:grid-cols-4 gap-4">
        <label className="text-sm font-medium text-[#475569] md:col-span-2">
          Tìm người dùng
          <input value={query} onChange={(event) => setQuery(event.target.value)}
            placeholder="Họ tên, Email hoặc Tên đăng nhập"
            className="mt-1.5 w-full h-10 px-3 rounded border border-[#CBD5E1] text-sm text-[#0F172A] outline-none focus:border-[#0284C7]" />
        </label>
        <label className="text-sm font-medium text-[#475569]">
          Phòng ban
          <select value={departmentId} onChange={(event) => setDepartmentId(event.target.value)}
            className="mt-1.5 w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] outline-none focus:border-[#0284C7]">
            <option value="">Tất cả phòng ban</option>
            {options.departments.map((department) => (
              <option key={department.id} value={department.id}>{department.name}</option>
            ))}
          </select>
        </label>
        <label className="text-sm font-medium text-[#475569]">
          Trạng thái
          <select value={status} onChange={(event) => setStatus(event.target.value)}
            className="mt-1.5 w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] outline-none focus:border-[#0284C7]">
            <option value="">Tất cả trạng thái</option>
            {Object.entries(STATUS_LABELS).map(([value, label]) => (
              <option key={value} value={value}>{label}</option>
            ))}
          </select>
        </label>
      </div>

      <div className="bg-white border border-[#E2E8F0] rounded-lg overflow-hidden">
        <div className="overflow-x-auto">
          <table className="w-full min-w-[920px] text-left text-sm">
            <thead className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-[#475569]">
              <tr>
                {['Người dùng', 'Email', 'Phòng ban', 'Vai trò', 'Trạng thái', 'Thao tác'].map((label) => (
                  <th key={label} className={`px-4 py-3 font-semibold whitespace-nowrap ${label === 'Thao tác' ? 'text-right' : ''}`}>
                    {label}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody className="divide-y divide-[#E2E8F0]">
              {loading ? (
                <tr><td colSpan={6} className="p-10 text-center text-[#64748B]">Đang tải danh sách người dùng...</td></tr>
              ) : users.length === 0 ? (
                <tr><td colSpan={6} className="p-10 text-center text-[#64748B]">
                  <Users className="w-8 h-8 mx-auto mb-2" />
                  Không có người dùng khớp bộ lọc.
                </td></tr>
              ) : users.map((user) => (
                <tr key={user.id} className="hover:bg-[#F8FAFC]">
                  <td className="px-4 py-3 min-w-[220px]">
                    <p className="font-semibold text-[#0F172A]">{user.fullName}</p>
                    <p className="mt-1 text-xs text-[#64748B]">
                      {user.username ?? '—'}{user.jobTitle ? ` · ${user.jobTitle}` : ''}
                    </p>
                  </td>
                  <td className="px-4 py-3 text-[#475569] whitespace-nowrap">{user.email}</td>
                  <td className="px-4 py-3 text-[#475569] whitespace-nowrap">{user.departmentName}</td>
                  <td className="px-4 py-3 text-[#475569] whitespace-nowrap">{user.roleName}</td>
                  <td className="px-4 py-3 whitespace-nowrap">
                    <Badge status={STATUS_BADGES[user.status] ?? 'draft'} text={STATUS_LABELS[user.status] ?? user.status} />
                  </td>
                  <td className="px-4 py-3 text-right whitespace-nowrap">
                    {canManageUsers ? (
                      <div className="flex justify-end gap-2">
                        <Button
                          variant="secondary"
                          size="sm"
                          icon={Pencil}
                          disabled={Boolean(error) || optionsLoading || Boolean(optionsError) || options.departments.length === 0 || options.roles.length === 0}
                          title={optionsLoading ? 'Đang tải danh sách Phòng ban và Vai trò...' : (optionsError || undefined)}
                          aria-label={`Sửa tài khoản ${user.fullName}`}
                          onClick={() => openEdit(user)}
                        >
                          Sửa
                        </Button>
                        {user.status === 'Locked' ? (
                          <Button variant="secondary" size="sm" icon={Unlock}
                            aria-label={`Mở khóa tài khoản ${user.fullName}`}
                            onClick={() => setAccountAction({ type: 'unlock', user })}>
                            Mở khóa
                          </Button>
                        ) : user.id !== userId && (
                          // Chính mình: không tự khóa (UC-22 A1); đổi mật khẩu của mình dùng UC-24.
                          <>
                            <Button variant="destructive" size="sm" icon={Lock}
                              aria-label={`Khóa tài khoản ${user.fullName}`}
                              onClick={() => setAccountAction({ type: 'lock', user })}>
                              Khóa
                            </Button>
                            <Button variant="secondary" size="sm" icon={KeyRound}
                              aria-label={`Đặt lại mật khẩu của ${user.fullName}`}
                              onClick={() => setAccountAction({ type: 'reset', user })}>
                              Đặt lại mật khẩu
                            </Button>
                          </>
                        )}
                      </div>
                    ) : (
                      <span className="text-xs text-[#64748B]">Chỉ xem</span>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      <div className="px-1 text-sm text-[#475569] space-y-2">
        <p className="font-semibold flex items-center gap-2"><Info size={16} />Lưu ý</p>
        <p>{ORGANIZATION_LABELS}</p>
        <p>Không xóa cứng người dùng để bảo toàn Nhật ký thao tác; dùng chức năng Khóa tài khoản khi cần ngăn đăng nhập.</p>
      </div>

      {accountAction && accountAction.type !== 'reset' && (
        <LockUnlockModal mode={accountAction.type} user={accountAction.user}
          onClose={() => setAccountAction(null)}
          onDone={(message) => { setAccountAction(null); setNotice(message); loadUsers(); }} />
      )}
      {accountAction?.type === 'reset' && (
        <ResetPasswordModal user={accountAction.user}
          onClose={() => setAccountAction(null)}
          onDone={(message) => { setNotice(message); loadUsers(); }} />
      )}

      <Modal isOpen={formOpen} onClose={() => { if (!submitting) setFormOpen(false); }}
        title={editing ? 'Chỉnh sửa người dùng' : 'Thêm người dùng'}
        subtitle={editing ? 'Tên đăng nhập không thay đổi được sau khi tạo.' : 'Tài khoản mới ở trạng thái Đang hoạt động và phải đổi mật khẩu ở lần đăng nhập đầu tiên.'}
        footer={<>
          <Button variant="secondary" onClick={() => setFormOpen(false)} disabled={submitting}>Hủy</Button>
          <Button type="submit" form="user-form" icon={Save} disabled={submitting}>
            {submitting ? 'Đang lưu…' : 'Lưu người dùng'}
          </Button>
        </>}>
        <form id="user-form" noValidate onSubmit={submit} className="space-y-4">
          {formMessage && <AlertBanner type="error" title="Chưa thể lưu người dùng" message={formMessage} />}
          <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
            <InputField label="Họ và tên" required name="fullName" value={form.fullName}
              error={errors.fullName} disabled={submitting} onChange={(event) => changeField('fullName', event.target.value)} />
            <InputField label="Email" required type="email" name="email" value={form.email}
              error={errors.email} disabled={submitting} onChange={(event) => changeField('email', event.target.value)} />
            <InputField label="Tên đăng nhập" required={!editing} name="username" value={form.username}
              readOnly={!!editing} disabled={submitting} error={errors.username}
              helperText={editing ? 'Không sửa được sau khi tạo.' : '3-50 ký tự: chữ thường, số, dấu chấm, gạch dưới, gạch nối.'}
              onChange={(event) => changeField('username', event.target.value)} />
            <InputField label="Số điện thoại" name="phone" type="tel" value={form.phone}
              error={errors.phone} disabled={submitting} onChange={(event) => changeField('phone', event.target.value)} />
            <label className="text-sm font-medium text-[#475569]">
              Phòng ban <span className="text-red-500">*</span>
              <select value={form.departmentId} disabled={submitting}
                onChange={(event) => changeField('departmentId', event.target.value)}
                className="mt-1.5 w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] outline-none focus:border-[#0284C7]">
                <option value="">Chọn phòng ban</option>
                {options.departments.map((department) => (
                  <option key={department.id} value={department.id}>{department.name}</option>
                ))}
              </select>
              {errors.departmentId && <span className="mt-1 block text-xs text-[#BE123C]">{errors.departmentId}</span>}
            </label>
            <label className="text-sm font-medium text-[#475569]">
              Vai trò <span className="text-red-500">*</span>
              <select value={form.roleId} disabled={submitting}
                onChange={(event) => changeField('roleId', event.target.value)}
                className="mt-1.5 w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] outline-none focus:border-[#0284C7]">
                <option value="">Chọn vai trò</option>
                {options.roles.map((role) => (
                  <option key={role.id} value={role.id}>{role.name}</option>
                ))}
              </select>
              {errors.roleId && <span className="mt-1 block text-xs text-[#BE123C]">{errors.roleId}</span>}
            </label>
            <label className="text-sm font-medium text-[#475569] md:col-span-2">
              Chức danh
              <select value={form.jobTitle} disabled={submitting}
                onChange={(event) => changeField('jobTitle', event.target.value)}
                className="mt-1.5 w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] outline-none focus:border-[#0284C7]">
                <option value="">Chưa xác định</option>
                {JOB_TITLES.map((title) => <option key={title} value={title}>{title}</option>)}
                {form.jobTitle && !JOB_TITLES.includes(form.jobTitle) && (
                  <option value={form.jobTitle}>{form.jobTitle}</option>
                )}
              </select>
              {errors.jobTitle && <span className="mt-1 block text-xs text-[#BE123C]">{errors.jobTitle}</span>}
            </label>
          </div>
        </form>
      </Modal>
    </div>
  );
}

// Modal Khóa / Mở khóa tài khoản (UC-22). Khóa gọi precheck để báo Hồ sơ chờ duyệt bị ảnh hưởng (A2).
function LockUnlockModal({ mode, user, onClose, onDone }) {
  const locking = mode === 'lock';
  const [reason, setReason] = useState('');
  const [impact, setImpact] = useState(null);
  const [loading, setLoading] = useState(locking);
  const [precheckError, setPrecheckError] = useState('');
  const [precheckRun, setPrecheckRun] = useState(0);
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState('');
  const [reasonError, setReasonError] = useState('');

  useEffect(() => {
    if (!locking) return undefined;
    let active = true;
    setLoading(true);
    setPrecheckError('');
    getUserLockPrecheck(user.id)
      .then((result) => { if (active) setImpact(result); })
      .catch((err) => { if (active) { setImpact(null); setPrecheckError(errorMessage(err)); } })
      .finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, [locking, user.id, precheckRun]);

  const blocked = impact?.pendingApprovals.some((document) => !document.hasOtherApprover) ?? false;

  async function submit(event) {
    event.preventDefault();
    setSaving(true);
    setMessage('');
    setReasonError('');
    try {
      await (locking ? lockUser : unlockUser)(user.id, reason);
      onDone(locking
        ? `Đã khóa tài khoản ${user.fullName}. Mọi phiên đăng nhập của người này đã bị thu hồi.`
        : `Đã mở khóa tài khoản ${user.fullName}. Người này cần đăng nhập lại.`);
    } catch (err) {
      if (err.status === 400 && err.payload?.errors?.reason) setReasonError(err.payload.errors.reason.join(' '));
      else setMessage(errorMessage(err));
      // Tình huống đổi sau precheck: kiểm tra lại để danh sách Hồ sơ chặn đầy đủ và nút xác nhận bị khóa.
      if (err.status === 409 && err.payload?.code === 'user.last_approver') setPrecheckRun((run) => run + 1);
      setSaving(false);
    }
  }

  return (
    <Modal isOpen onClose={() => { if (!saving) onClose(); }}
      title={locking ? 'Khóa tài khoản' : 'Mở khóa tài khoản'}
      subtitle={`${user.fullName} · ${user.email}`}
      footer={<>
        <Button variant="secondary" onClick={onClose} disabled={saving}>Hủy</Button>
        <Button type="submit" form="account-lock-form" variant={locking ? 'destructive' : 'primary'}
          icon={locking ? Lock : Unlock} disabled={saving || !reason.trim() || (locking && (loading || impact === null || blocked))}>
          {saving ? 'Đang lưu…' : locking ? 'Xác nhận khóa' : 'Xác nhận mở khóa'}
        </Button>
      </>}>
      <form id="account-lock-form" noValidate onSubmit={submit} className="space-y-4">
        {message && <AlertBanner type="error" title="Chưa thể thực hiện" message={message} />}
        {locking && precheckError && (
          <AlertBanner type="error" title="Không kiểm tra được hồ sơ đang chờ duyệt" message={precheckError}>
            <Button variant="secondary" className="mt-2" onClick={() => setPrecheckRun((run) => run + 1)}>Thử lại</Button>
          </AlertBanner>
        )}
        {locking && loading && <p className="text-sm text-[#64748B]">Đang kiểm tra hồ sơ đang chờ duyệt…</p>}
        {impact?.pendingApprovals.length > 0 && (
          <AlertBanner type={blocked ? 'error' : 'warning'}
            title={blocked
              ? 'Không thể khóa: người này là Người duyệt hợp lệ cuối cùng'
              : 'Người này đang là Người duyệt của hồ sơ chờ duyệt'}>
            <ul className="mt-1 list-disc pl-5 text-sm">
              {impact.pendingApprovals.map((document) => (
                <li key={document.approvalInstanceId}>
                  {document.documentCode ?? document.documentTypeName} · bước {document.stepName}
                  {document.hasOtherApprover ? ' (còn người duyệt khác)' : ' (không còn người duyệt khác)'}
                </li>
              ))}
            </ul>
          </AlertBanner>
        )}
        {impact?.workflowSteps.length > 0 && (
          <AlertBanner type="warning" title="Quy trình duyệt đang chỉ định đích danh người này"
            message={`Cập nhật người duyệt ở các bước: ${impact.workflowSteps.join(', ')}.`} />
        )}
        <InputField label="Lý do" required name="reason" value={reason} error={reasonError} disabled={saving}
          helperText="Tối đa 500 ký tự, ghi vào Nhật ký hệ thống."
          onChange={(event) => { setReason(event.target.value); setReasonError(''); }} />
      </form>
    </Modal>
  );
}

// Modal Đặt lại mật khẩu (UC-23): bước 1 xác nhận, bước 2 hiện mật khẩu tạm đúng một lần (ADR 0011).
// Component bị gỡ khi đóng nên mật khẩu tạm không còn trong state.
function ResetPasswordModal({ user, onClose, onDone }) {
  const [temporaryPassword, setTemporaryPassword] = useState('');
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState('');
  const [copied, setCopied] = useState(false);

  async function confirm() {
    setSaving(true);
    setMessage('');
    try {
      const result = await resetUserPassword(user.id);
      setTemporaryPassword(result.temporaryPassword);
      onDone(`Đã đặt lại mật khẩu cho ${user.fullName}.`);
    } catch (err) {
      setMessage(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  async function copy() {
    try {
      await navigator.clipboard.writeText(temporaryPassword);
      setCopied(true);
    } catch {
      setMessage('Không sao chép được. Hãy chọn và sao chép thủ công.');
    }
  }

  return (
    // Đã hiện mật khẩu tạm thì chỉ đóng bằng nút "Đóng", tránh Esc/bấm nền làm mất mật khẩu chỉ hiện một lần.
    <Modal isOpen onClose={() => { if (!saving && !temporaryPassword) onClose(); }} title="Đặt lại mật khẩu"
      subtitle={`${user.fullName} · ${user.email}`}
      footer={temporaryPassword
        ? <Button onClick={onClose}>Đóng</Button>
        : <>
          <Button variant="secondary" onClick={onClose} disabled={saving}>Hủy</Button>
          <Button icon={KeyRound} onClick={confirm} disabled={saving}>
            {saving ? 'Đang xử lý…' : 'Xác nhận đặt lại'}
          </Button>
        </>}>
      <div className="space-y-4">
        {message && <AlertBanner type="error" title="Chưa thể thực hiện" message={message} />}
        {temporaryPassword ? (
          <>
            <div className="flex items-center gap-3">
              <code className="flex-1 rounded border border-[#CBD5E1] bg-[#F8FAFC] px-3 py-2 text-base font-mono select-all">
                {temporaryPassword}
              </code>
              <Button variant="secondary" icon={Copy} onClick={copy}>{copied ? 'Đã sao chép' : 'Sao chép'}</Button>
            </div>
            <AlertBanner type="warning" title="Chỉ hiển thị một lần"
              message="Mật khẩu chỉ hiển thị một lần; nhân viên phải đổi mật khẩu ở lần đăng nhập kế tiếp." />
          </>
        ) : (
          <p className="text-sm text-[#475569]">
            Hệ thống sẽ tạo mật khẩu tạm cho tài khoản này, thu hồi mọi phiên đăng nhập hiện có và bắt buộc
            đổi mật khẩu ở lần đăng nhập kế tiếp. Mật khẩu cũ không dùng được nữa.
          </p>
        )}
      </div>
    </Modal>
  );
}
