import useInvalidField from '../hooks/useInvalidField';
import React, { useEffect, useRef, useState } from 'react';
import { useLocation, useNavigate, useSearchParams } from 'react-router';
import { AlertCircle, ExternalLink, Plus, Save, Pencil } from 'lucide-react';
import Card from '../components/ui/Card';
import InputField from '../components/ui/InputField';
import Button from '../components/ui/Button';
import Badge from '../components/ui/Badge';
import AlertBanner from '../components/ui/AlertBanner';
import Modal from '../components/ui/Modal';
import CustomerList from './CustomerList';
import useAuthUser from '../hooks/useAuthUser';
import { apiFetch, getDevUserId } from '../services/api';
import { PERMISSIONS } from '../services/permissions';

const ENDPOINT = '/api/v1/customers';
const EMPTY_FORM = {
  name: '', taxCode: '', address: '', representative: '', position: '',
  contactPerson: '', phone: '', email: ''
};
const FIELD_GROUPS = [
  {
    title: 'Thông tin doanh nghiệp',
    subtitle: 'Thông tin nhận diện và địa chỉ đăng ký của khách hàng.',
    fields: [
      { name: 'taxCode', label: 'Mã số thuế', required: true, helperText: '10 chữ số hoặc 10 số-3 số cho đơn vị phụ thuộc.' },
      { name: 'name', label: 'Tên khách hàng', required: true, wide: true },
      { name: 'address', label: 'Địa chỉ', required: true, wide: true },
      { name: 'representative', label: 'Người đại diện', required: true },
      { name: 'position', label: 'Chức vụ' }
    ]
  },
  {
    title: 'Thông tin liên hệ',
    subtitle: 'Đầu mối trao đổi nghiệp vụ và chứng từ hợp đồng.',
    fields: [
      { name: 'contactPerson', label: 'Người liên hệ', required: true },
      { name: 'phone', label: 'Số điện thoại', type: 'tel', required: true },
      { name: 'email', label: 'Email', type: 'email', wide: true }
    ]
  }
];

function statusLabel(status) {
  return status === 'Suspended' ? 'Tạm ngưng' : 'Đang hoạt động';
}

function CustomerStatus({ status }) {
  return <Badge status={status === 'Suspended' ? 'warning' : 'active'} text={statusLabel(status)} />;
}

function errorMessage(error, fallback) {
  if (error.status === 401) return 'Vui lòng chọn người dùng để tiếp tục.';
  if (error.status === 403) return 'Chỉ Nhân viên Kinh doanh và Trưởng phòng Kinh doanh được quản lý khách hàng.';
  if (error.status === 404) return 'Không tìm thấy hồ sơ khách hàng.';
  return error.payload?.title ?? fallback;
}

export default function CustomerPage({ onCreateContractForCustomer }) {
  const { can } = useAuthUser();
  const canCreateCustomer = can(PERMISSIONS.CustomerCreate);
  const canUpdateCustomer = can(PERMISSIONS.CustomerUpdate);
  const canSuspendCustomer = can(PERMISSIONS.CustomerSuspend);
  const canCreateContract = can(PERMISSIONS.ContractCreate);
  const [searchParams, setSearchParams] = useSearchParams();
  const location = useLocation();
  const navigate = useNavigate();
  const customerId = searchParams.get('id');
  // Mở từ Yêu cầu đăng ký sử dụng dịch vụ (UC-51) thì điền sẵn thông tin khách hàng đã khai.
  const [formData, setFormData] = useState(() => ({ ...EMPTY_FORM, ...location.state?.prefill }));
  const [saved, setSaved] = useState(null);
  const [createdId, setCreatedId] = useState(null);
  const [errors, setErrors] = useState({});
  const [message, setMessage] = useState('');
  const [existing, setExisting] = useState(null);
  const [submitting, setSubmitting] = useState(false);
  const [loading, setLoading] = useState(false);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [editing, setEditing] = useState(false);
  const [statusAction, setStatusAction] = useState(null);
  const [reason, setReason] = useState('');
  const [notice, setNotice] = useState('');
  const [listRevision, setListRevision] = useState(0);
  const [readAttempt, setReadAttempt] = useState(0);
  const [devUserId, setDevUserId] = useState(getDevUserId);
  const saving = useRef(false);
  const requestGeneration = useRef(0);
  const busy = submitting || loading;
  const trackSubmit = useInvalidField(errors, busy);

  useEffect(() => {
    const userChanged = () => {
      requestGeneration.current++;
      saving.current = false;
      setSubmitting(false);
      setSaved(null);
      setFormData({ ...EMPTY_FORM });
      setEditing(false);
      setStatusAction(null);
      setCancelOpen(false);
      setCreatedId(null);
      setExisting(null);
      setNotice('');
      setDevUserId(getDevUserId());
    };
    window.addEventListener('dev-user-changed', userChanged);
    return () => window.removeEventListener('dev-user-changed', userChanged);
  }, []);

  useEffect(() => {
    requestGeneration.current++;
    saving.current = false;
    setSubmitting(false);
    setEditing(false);
    setStatusAction(null);
    setCancelOpen(false);
    setNotice('');
    setSaved(null);
    if (!customerId) {
      setSaved(null);
      setLoading(false);
      return () => { requestGeneration.current++; };
    }
    const controller = new AbortController();
    setLoading(true);
    setMessage('');
    apiFetch(`${ENDPOINT}/${encodeURIComponent(customerId)}`, { signal: controller.signal })
      .then((customer) => {
        if (!controller.signal.aborted) {
          setSaved(customer);
          setExisting(null);
          setErrors({});
        }
      })
      .catch((error) => {
        if (!controller.signal.aborted) {
          setMessage(errorMessage(error, 'Không thể mở hồ sơ. Vui lòng thử lại.'));
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => { controller.abort(); requestGeneration.current++; };
  }, [customerId, devUserId, readAttempt]);

  function changeField(name, value) {
    setFormData((previous) => ({ ...previous, [name]: value }));
    setErrors((previous) => ({ ...previous, [name]: null }));
    if (name === 'taxCode') setExisting(null);
  }

  async function submit(event) {
    event.preventDefault();
    if (saving.current || loading) return;
    saving.current = true;
    setSubmitting(true);
    setErrors({});
    setMessage('');
    setExisting(null);
    setNotice('');
    const generation = requestGeneration.current;
    try {
      const customer = await apiFetch(editing ? `${ENDPOINT}/${saved.id}` : ENDPOINT, {
        method: editing ? 'PUT' : 'POST', body: JSON.stringify(editing ? { ...formData, version: saved.version } : formData)
      });
      if (generation !== requestGeneration.current) return;
      const wasEditing = editing;
      setEditing(false);
      setListRevision(n => n + 1);
      if (wasEditing) setNotice(customer.version === saved.version ? 'Không có thay đổi.' : 'Đã cập nhật thông tin khách hàng.');
      setSaved(customer);
      setCreatedId(wasEditing ? null : customer.id);
      if (!wasEditing) setSearchParams({ id: customer.id }, { replace: true });
    } catch (error) {
      if (generation !== requestGeneration.current) return;
      if (error.payload?.code === 'customer.version_conflict') {
        await reloadAfterConflict(error, generation);
      } else if (error.status === 400 && error.payload?.code === 'customer.validation_failed') {
        const fieldErrors = Object.fromEntries(Object.entries(error.payload.errors ?? {})
          .map(([name, messages]) => [name, messages.join(' ')]));
        setErrors(fieldErrors);
        setMessage('Vui lòng kiểm tra các thông tin được đánh dấu bên dưới.');
      } else if (error.status === 409 && error.payload?.code === 'customer.tax_code_exists') {
        setExisting(error.payload.existingCustomer);
        if (editing) setErrors({ taxCode: 'Mã số thuế đã thuộc khách hàng khác.' });
      } else {
        setMessage(errorMessage(error, 'Không thể lưu khách hàng. Vui lòng thử lại.'));
      }
    } finally {
      if (generation === requestGeneration.current) {
        saving.current = false;
        setSubmitting(false);
      }
    }
  }

  async function reloadAfterConflict(error, generation) {
    setMessage(error.payload.title);
    setEditing(false);
    setStatusAction(null);
    setErrors({});
    try {
      const customer = await apiFetch(`${ENDPOINT}/${customerId}`);
      if (generation === requestGeneration.current) setSaved(customer);
    } catch {
      if (generation === requestGeneration.current) {
        setSaved(null);
        setMessage('Không thể tải dữ liệu mới nhất. Vui lòng thử mở lại hồ sơ.');
      }
    }
  }

  function startEdit() {
    setFormData(Object.fromEntries(Object.keys(EMPTY_FORM).map(key => [key, saved[key] ?? ''])));
    setEditing(true);
    setErrors({});
    setExisting(null);
    setMessage('');
    setNotice('');
    setCreatedId(null);
  }

  function openStatusAction(action) {
    setStatusAction(action);
    setReason('');
    setErrors({});
    setMessage('');
    setNotice('');
    setCreatedId(null);
  }

  async function changeStatus() {
    if (saving.current || loading) return;
    if (!reason.trim()) { setErrors({ reason: 'Vui lòng nhập lý do.' }); return; }
    saving.current = true;
    setSubmitting(true);
    setErrors({});
    setMessage('');
    const generation = requestGeneration.current;
    try {
      const customer = await apiFetch(`${ENDPOINT}/${saved.id}/${statusAction}`, {
        method: 'POST', body: JSON.stringify({ reason, version: saved.version })
      });
      if (generation !== requestGeneration.current) return;
      setSaved(customer);
      setStatusAction(null);
      setListRevision(n => n + 1);
      setNotice(statusAction === 'suspend' ? 'Đã tạm ngưng khách hàng.' : 'Đã kích hoạt lại khách hàng.');
    } catch (error) {
      if (generation !== requestGeneration.current) return;
      if (['customer.version_conflict', 'customer.status_changed'].includes(error.payload?.code)) {
        await reloadAfterConflict(error, generation);
      } else {
        if (error.payload?.errors) setErrors(Object.fromEntries(Object.entries(error.payload.errors).map(([key, messages]) => [key, messages.join(' ')])));
        setMessage(errorMessage(error, 'Không thể đổi trạng thái khách hàng. Vui lòng thử lại.'));
      }
    } finally {
      if (generation === requestGeneration.current) { saving.current = false; setSubmitting(false); }
    }
  }

  function startNew() {
    setEditing(false);
    setStatusAction(null);
    setNotice('');
    setFormData({ ...EMPTY_FORM });
    setSaved(null);
    setCreatedId(null);
    setErrors({});
    setExisting(null);
    setMessage('');
    setSearchParams({}, { replace: true });
  }

  function discard() {
    setCancelOpen(false);
    if (editing) { setEditing(false); setErrors({}); setExisting(null); return; }
    startNew();
    if (location.key !== 'default' && window.history.state?.idx > 0) navigate(-1);
  }

  const viewing = saved && saved.id === customerId;
  const status = viewing ? saved.status : 'Active';
  const warningContracts = (saved?.contracts ?? []).filter(c => ['PendingApproval', 'Approved', 'Active'].includes(c.status));
  const contractStatus = { Draft: 'Nháp', PendingApproval: 'Chờ duyệt', RevisionRequested: 'Yêu cầu sửa', Rejected: 'Từ chối', Approved: 'Đã duyệt', Active: 'Hiệu lực', Expired: 'Hết hạn', Cancelled: 'Đã hủy' };

  return (
    <div className="space-y-6" aria-busy={busy}>
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <div className="flex flex-wrap items-center gap-3">
            <h1 className="text-2xl font-heading font-bold text-[#0F172A] tracking-tight">
              {viewing ? saved.name : 'Tạo hồ sơ khách hàng'}
            </h1>
            {viewing && <CustomerStatus status={status} />}
          </div>
          <p className="text-sm text-[#475569] mt-1">
            {viewing ? `${saved.code} · Hồ sơ khách hàng` : 'Thêm thông tin khách hàng để sử dụng khi lập hợp đồng.'}
          </p>
        </div>
        {viewing && !editing && <div className="flex flex-wrap gap-3">
          <Button variant="ghost" disabled={busy} onClick={startNew}>Danh sách khách hàng</Button>
          {canCreateCustomer && <Button variant="secondary" icon={Plus} disabled={busy} onClick={startNew}>Tạo khách hàng mới</Button>}
        </div>}
      </div>

      <div aria-live="polite" className="space-y-4">
        {loading && <p className="text-sm text-[#475569]" role="status">Đang mở hồ sơ khách hàng…</p>}
        {message && (
          <div role="alert">
            <AlertBanner type="error" title="Chưa thể hoàn tất thao tác" message={message}>
              {customerId && <Button variant="ghost" size="sm" disabled={busy} onClick={() => setReadAttempt((n) => n + 1)}>Thử mở lại</Button>}
            </AlertBanner>
          </div>
        )}
        {(!viewing || editing) && existing && (
          <AlertBanner type="warning" title="Khách hàng đã tồn tại"
            message={`Mã số thuế ${formData.taxCode} đã được sử dụng. Dữ liệu bạn đang nhập vẫn được giữ nguyên.`}>
            <div className="mt-3 flex flex-wrap items-center justify-between gap-4 rounded border border-[#FDE68A] bg-white p-4">
              <div>
                <p className="font-semibold text-[#0F172A]">{existing.code} · {existing.name}</p>
                <div className="mt-2"><CustomerStatus status={existing.status} /></div>
                {existing.status === 'Suspended' && <p className="mt-2 text-sm">Hồ sơ đang Tạm ngưng. Hãy dùng chức năng kích hoạt lại riêng khi cần sử dụng tiếp.</p>}
              </div>
              <Button icon={ExternalLink} disabled={busy} onClick={() => {
                setCreatedId(null);
                if (customerId === existing.id) setReadAttempt((n) => n + 1);
                else setSearchParams({ id: existing.id }, { replace: true });
              }}>Mở hồ sơ cũ</Button>
            </div>
          </AlertBanner>
        )}
        {notice && <p role="status" className="rounded border border-teal-200 bg-teal-50 p-4 text-sm text-teal-800">{notice}</p>}
        {viewing && createdId === saved.id && (
          <AlertBanner type="success" title="Đã tạo hồ sơ khách hàng" message="Thông tin đã được lưu. Bạn có thể tạo hợp đồng cho khách hàng này." />
        )}
      </div>

      {!customerId && <CustomerList userId={devUserId} revision={listRevision} disabled={busy}
        onOpen={id => { setFormData({ ...EMPTY_FORM }); setSearchParams({ id }); }} />}

      {((!customerId && canCreateCustomer) || viewing) && <div className="flex flex-col lg:flex-row gap-6 items-start">
        <div className="flex-1 w-full space-y-6">
          {!viewing || editing ? (
            <form noValidate onSubmitCapture={trackSubmit} onSubmit={submit} className="space-y-6">
              {FIELD_GROUPS.map((group, index) => (
                <Card key={group.title} title={group.title} subtitle={group.subtitle}>
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-5">
                    {index === 0 && <InputField label="Mã khách hàng" value={editing ? saved.code : "Tự động sinh"} readOnly />}
                    {group.fields.map(({ name, label, wide, ...props }) => (
                      <InputField key={name} name={name} label={label} {...props}
                        className={wide ? 'md:col-span-2' : ''} value={formData[name]}
                        error={errors[name]} disabled={busy} onChange={(event) => changeField(name, event.target.value)} />
                    ))}
                  </div>
                </Card>
              ))}
              {editing && <h2 className="sr-only">Chỉnh sửa thông tin khách hàng</h2>}
              <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 flex flex-wrap items-center justify-between gap-4">
                <p className="text-sm text-[#475569]">Kiểm tra thông tin trước khi lưu hồ sơ.</p>
                <div className="flex gap-3">
                  <Button variant="secondary" disabled={busy} onClick={() => setCancelOpen(true)}>Hủy</Button>
                  <Button type="submit" icon={Save} disabled={busy}>{submitting ? 'Đang lưu…' : editing ? 'Lưu thay đổi' : 'Lưu khách hàng'}</Button>
                </div>
              </div>
            </form>
          ) : (
            <div className="space-y-6">
              {FIELD_GROUPS.map((group, index) => (
                <Card key={group.title} title={group.title}>
                  <dl className="grid grid-cols-1 md:grid-cols-2 gap-5 text-sm">
                    {index === 0 && <div><dt className="text-xs text-[#64748B] mb-1">Mã khách hàng</dt><dd className="font-semibold">{saved.code}</dd></div>}
                    {group.fields.map(({ name, label, wide }) => (
                      <div key={name} className={wide ? 'md:col-span-2' : ''}>
                        <dt className="text-xs text-[#64748B] mb-1">{label}</dt>
                        <dd className="font-medium break-words">{saved[name] || '—'}</dd>
                      </div>
                    ))}
                  </dl>
                </Card>
              ))}
              <Card title="Hợp đồng của khách hàng">
                {saved.contracts?.length ? <ul className="divide-y divide-[#E2E8F0] text-sm">{saved.contracts.map(c =>
                  <li key={c.id} className="py-3 flex justify-between gap-4"><span>{c.code} · {c.name}</span><span className="shrink-0 text-[#475569]">{contractStatus[c.status] ?? c.status}</span></li>
                )}</ul> : <p className="text-sm text-[#64748B]">Chưa có hợp đồng.</p>}
              </Card>
              {(canUpdateCustomer || canSuspendCustomer || canCreateContract) && (
                <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 flex flex-wrap items-center justify-between gap-4">
                  <div className="flex flex-wrap gap-3">
                    {canUpdateCustomer && <Button variant="secondary" icon={Pencil} disabled={busy} onClick={startEdit}>Chỉnh sửa</Button>}
                    {canSuspendCustomer && <Button variant={status === 'Active' ? 'destructive' : 'secondary'} disabled={busy}
                      onClick={() => openStatusAction(status === 'Active' ? 'suspend' : 'reactivate')}>
                      {status === 'Active' ? 'Tạm ngưng' : 'Kích hoạt lại'}
                    </Button>}
                  </div>
                  {canCreateContract && <Button icon={Plus} disabled={busy || status === 'Suspended'} onClick={() => onCreateContractForCustomer?.({
                    ...saved, statusText: statusLabel(saved.status)
                  })}>Tạo hợp đồng</Button>}
                </div>
              )}
            </div>
          )}
        </div>

        <aside className="w-full lg:w-[300px] shrink-0 space-y-6">
          <Card title="Hồ sơ khách hàng" bodyClassName="p-5 space-y-3">
            <p className="text-xs text-[#475569]">{viewing ? 'Trạng thái hiện tại' : 'Trạng thái sau khi lưu'}</p>
            <CustomerStatus status={status} />
            <p className="text-sm text-[#475569]">{status === 'Suspended'
              ? 'Khách hàng Tạm ngưng cần được kích hoạt lại trước khi lập hợp đồng mới.'
              : 'Hồ sơ đang hoạt động có thể được sử dụng khi lập hợp đồng.'}</p>
          </Card>
          {viewing && saved.suspensionReason && <Card title="Lý do tạm ngưng gần nhất"><p className="text-sm whitespace-pre-wrap break-words">{saved.suspensionReason}</p></Card>}
          {viewing && (
            <Card title="Thông tin ghi nhận" bodyClassName="p-5">
              <dl className="space-y-4 text-sm">
                <div><dt className="text-xs text-[#64748B]">Người tạo</dt><dd className="font-semibold mt-1">{saved.createdBy.fullName}</dd></div>
                <div><dt className="text-xs text-[#64748B]">Ngày tạo</dt><dd className="mt-1">{new Date(saved.createdAt).toLocaleString('vi-VN')}</dd></div>
                <div><dt className="text-xs text-[#64748B]">Bộ phận</dt><dd className="mt-1">{saved.createdBy.departmentName}</dd></div>
              </dl>
            </Card>
          )}
          <div className="px-3 text-sm text-[#475569] space-y-3">
            <p className="font-semibold flex items-center gap-2"><AlertCircle size={16} />Thông tin cần chuẩn bị</p>
            <p>Mã số thuế giúp nhận diện khách hàng đã có trong hệ thống, tránh tạo hồ sơ trùng.</p>
            <p className="text-xs">Dấu * thể hiện thông tin bắt buộc.</p>
          </div>
        </aside>
      </div>}

      <Modal isOpen={!!statusAction} onClose={() => { if (!busy) setStatusAction(null); }}
        title={statusAction === 'suspend' ? 'Tạm ngưng khách hàng' : 'Kích hoạt lại khách hàng'}
        footer={<><Button variant="secondary" disabled={busy} onClick={() => setStatusAction(null)}>Hủy</Button>
          <Button disabled={busy || !reason.trim()} onClick={changeStatus}>{submitting ? 'Đang lưu…' : 'Xác nhận'}</Button></>}>
        <div className="space-y-4">
          {statusAction === 'suspend' && warningContracts.length > 0 && <AlertBanner type="warning" title="Khách hàng còn hợp đồng đang xử lý"
            message="Trạng thái hợp đồng giữ nguyên. Tạm ngưng sẽ chặn tạo hợp đồng mới và gửi duyệt hợp đồng Nháp / Yêu cầu sửa.">
            <ul className="mt-3 text-sm space-y-2">{warningContracts.map(c => <li key={c.id}>{c.code} · {c.name} · {contractStatus[c.status]}</li>)}</ul>
          </AlertBanner>}
          <InputField label="Lý do" required value={reason} error={errors.reason} disabled={busy} onChange={e => { setReason(e.target.value); setErrors({}); }} />
          {message && <p role="alert" className="text-sm text-[#BE123C]">{message}</p>}
        </div>
      </Modal>

      <Modal isOpen={cancelOpen} onClose={() => setCancelOpen(false)} title="Bỏ thông tin đang nhập?"
        footer={<><Button variant="secondary" onClick={() => setCancelOpen(false)}>Ở lại</Button><Button variant="destructive" onClick={discard}>Bỏ thông tin</Button></>}>
        <p className="text-sm text-[#475569]">Thông tin chưa lưu sẽ bị xóa. Bạn có muốn quay về trang trước?</p>
      </Modal>
    </div>
  );
}
