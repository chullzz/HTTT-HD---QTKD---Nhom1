import React, { useEffect, useRef, useState } from 'react';
import { useLocation, useNavigate, useSearchParams } from 'react-router';
import { AlertCircle, ExternalLink, Plus, Save } from 'lucide-react';
import Card from '../components/ui/Card';
import InputField from '../components/ui/InputField';
import Button from '../components/ui/Button';
import Badge from '../components/ui/Badge';
import AlertBanner from '../components/ui/AlertBanner';
import Modal from '../components/ui/Modal';
import { apiFetch, getDevUserId } from '../services/api';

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
  if (error.status === 403) return 'Chỉ Nhân viên Kinh doanh và Trưởng phòng Kinh doanh được tạo, xem khách hàng.';
  if (error.status === 404) return 'Không tìm thấy hồ sơ khách hàng.';
  return error.payload?.title ?? fallback;
}

export default function CustomerPage({ onCreateContractForCustomer }) {
  const [searchParams, setSearchParams] = useSearchParams();
  const location = useLocation();
  const navigate = useNavigate();
  const customerId = searchParams.get('id');
  const [formData, setFormData] = useState({ ...EMPTY_FORM });
  const [saved, setSaved] = useState(null);
  const [createdId, setCreatedId] = useState(null);
  const [errors, setErrors] = useState({});
  const [message, setMessage] = useState('');
  const [existing, setExisting] = useState(null);
  const [submitting, setSubmitting] = useState(false);
  const [loading, setLoading] = useState(false);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [readAttempt, setReadAttempt] = useState(0);
  const [devUserId, setDevUserId] = useState(getDevUserId);
  const saving = useRef(false);
  const busy = submitting || loading;

  useEffect(() => {
    const userChanged = () => setDevUserId(getDevUserId());
    window.addEventListener('dev-user-changed', userChanged);
    return () => window.removeEventListener('dev-user-changed', userChanged);
  }, []);

  useEffect(() => {
    if (!customerId) {
      setSaved(null);
      setLoading(false);
      return;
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
    return () => controller.abort();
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
    try {
      const customer = await apiFetch(ENDPOINT, { method: 'POST', body: JSON.stringify(formData) });
      setSaved(customer);
      setCreatedId(customer.id);
      setSearchParams({ id: customer.id }, { replace: true });
    } catch (error) {
      if (error.status === 400 && error.payload?.code === 'customer.validation_failed') {
        const fieldErrors = Object.fromEntries(Object.entries(error.payload.errors ?? {})
          .map(([name, messages]) => [name, messages.join(' ')]));
        setErrors(fieldErrors);
        setMessage('Vui lòng kiểm tra các thông tin được đánh dấu bên dưới.');
      } else if (error.status === 409 && error.payload?.code === 'customer.tax_code_exists') {
        setExisting(error.payload.existingCustomer);
      } else {
        setMessage(errorMessage(error, 'Không thể lưu khách hàng. Vui lòng thử lại.'));
      }
    } finally {
      saving.current = false;
      setSubmitting(false);
    }
  }

  function startNew() {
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
    startNew();
    if (location.key !== 'default' && window.history.state?.idx > 0) navigate(-1);
  }

  const viewing = saved && saved.id === customerId;
  const status = viewing ? saved.status : 'Active';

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
        {viewing && <Button variant="secondary" icon={Plus} disabled={busy} onClick={startNew}>Tạo khách hàng mới</Button>}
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
        {!viewing && existing && (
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
        {viewing && createdId === saved.id && (
          <AlertBanner type="success" title="Đã tạo hồ sơ khách hàng" message="Thông tin đã được lưu. Bạn có thể tạo hợp đồng cho khách hàng này." />
        )}
      </div>

      <div className="flex flex-col lg:flex-row gap-6 items-start">
        <div className="flex-1 w-full space-y-6">
          {!viewing ? (
            <form noValidate onSubmit={submit} className="space-y-6">
              {FIELD_GROUPS.map((group, index) => (
                <Card key={group.title} title={group.title} subtitle={group.subtitle}>
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-5">
                    {index === 0 && <InputField label="Mã khách hàng" value="Tự động sinh" readOnly />}
                    {group.fields.map(({ name, label, wide, ...props }) => (
                      <InputField key={name} name={name} label={label} {...props}
                        className={wide ? 'md:col-span-2' : ''} value={formData[name]}
                        error={errors[name]} disabled={busy} onChange={(event) => changeField(name, event.target.value)} />
                    ))}
                  </div>
                </Card>
              ))}
              <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 flex flex-wrap items-center justify-between gap-4">
                <p className="text-sm text-[#475569]">Kiểm tra thông tin trước khi lưu hồ sơ.</p>
                <div className="flex gap-3">
                  <Button variant="secondary" disabled={busy} onClick={() => setCancelOpen(true)}>Hủy</Button>
                  <Button type="submit" icon={Save} disabled={busy}>{submitting ? 'Đang lưu…' : 'Lưu khách hàng'}</Button>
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
              <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 flex flex-wrap items-center justify-between gap-4">
                <p className="text-sm text-[#475569]">Hồ sơ khách hàng chỉ đọc.</p>
                <Button icon={Plus} disabled={busy || status === 'Suspended'} onClick={() => onCreateContractForCustomer?.({
                  ...saved, statusText: statusLabel(saved.status)
                })}>Tạo hợp đồng</Button>
              </div>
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
      </div>

      <Modal isOpen={cancelOpen} onClose={() => setCancelOpen(false)} title="Bỏ thông tin đang nhập?"
        footer={<><Button variant="secondary" onClick={() => setCancelOpen(false)}>Ở lại</Button><Button variant="destructive" onClick={discard}>Bỏ thông tin</Button></>}>
        <p className="text-sm text-[#475569]">Thông tin chưa lưu sẽ bị xóa. Bạn có muốn quay về trang trước?</p>
      </Modal>
    </div>
  );
}
