import React, { useRef, useState } from 'react';
import { Send } from 'lucide-react';
import Card from '../components/ui/Card';
import InputField from '../components/ui/InputField';
import TextareaField from '../components/ui/TextareaField';
import Button from '../components/ui/Button';
import AlertBanner from '../components/ui/AlertBanner';
import Modal from '../components/ui/Modal';
import { apiFetch } from '../services/api';
import { newIdempotencyKey } from '../services/idempotencyKey';

// UC-51 / PB-52: Khách hàng gửi Yêu cầu đăng ký sử dụng dịch vụ, không cần đăng nhập.
const ENDPOINT = '/api/v1/service-registrations';
const EMPTY_FORM = {
  companyName: '', taxCode: '', address: '', representative: '',
  contactName: '', contactPhone: '', contactEmail: '', serviceNeeds: ''
};
const FIELD_GROUPS = [
  {
    title: 'Thông tin doanh nghiệp',
    subtitle: 'Thông tin nhận diện doanh nghiệp đăng ký sử dụng dịch vụ.',
    fields: [
      { name: 'taxCode', label: 'Mã số thuế', required: true, helperText: '10 chữ số hoặc 10 số-3 số cho đơn vị phụ thuộc.' },
      { name: 'companyName', label: 'Tên doanh nghiệp', required: true, wide: true, maxLength: 255 },
      { name: 'address', label: 'Địa chỉ', required: true, wide: true, maxLength: 500 },
      { name: 'representative', label: 'Người đại diện', required: true, maxLength: 150 }
    ]
  },
  {
    title: 'Thông tin liên hệ',
    subtitle: 'Nhân viên Kinh doanh sẽ liên hệ theo thông tin này.',
    fields: [
      { name: 'contactName', label: 'Người liên hệ', required: true, maxLength: 150 },
      { name: 'contactPhone', label: 'Số điện thoại', type: 'tel', required: true },
      { name: 'contactEmail', label: 'Email', type: 'email', required: true, wide: true, maxLength: 255 }
    ]
  }
];
const REQUIRED = [...FIELD_GROUPS.flatMap((g) => g.fields.map((f) => f.name)), 'serviceNeeds'];

export default function ServiceRegistrationPage() {
  const [formData, setFormData] = useState({ ...EMPTY_FORM });
  const [errors, setErrors] = useState({});
  const [message, setMessage] = useState('');
  const [receipt, setReceipt] = useState(null);
  const [submitting, setSubmitting] = useState(false);
  const [cancelOpen, setCancelOpen] = useState(false);
  const sending = useRef(false);
  // Một khóa cho mỗi lần mở form, giữ nguyên khi thử gửi lại (UC-51 bước 4).
  const [submitKey, setSubmitKey] = useState(newIdempotencyKey);

  function changeField(name, value) {
    setFormData((previous) => ({ ...previous, [name]: value }));
    setErrors((previous) => ({ ...previous, [name]: null }));
  }

  async function submit(event) {
    event.preventDefault();
    if (sending.current) return;
    const missing = Object.fromEntries(REQUIRED.filter((name) => !formData[name].trim())
      .map((name) => [name, 'Vui lòng nhập thông tin này.']));
    if (Object.keys(missing).length > 0) {
      setErrors(missing);
      setMessage('Vui lòng kiểm tra các thông tin được đánh dấu bên dưới.');
      return;
    }
    sending.current = true;
    setSubmitting(true);
    setErrors({});
    setMessage('');
    try {
      setReceipt(await apiFetch(ENDPOINT, {
        method: 'POST', body: JSON.stringify(formData), headers: { 'Idempotency-Key': submitKey }
      }));
    } catch (error) {
      if (error.status === 400 && error.payload?.code === 'service_registration.validation_failed') {
        setErrors(Object.fromEntries(Object.entries(error.payload.errors ?? {})
          .map(([name, messages]) => [name, messages.join(' ')])));
        setMessage('Vui lòng kiểm tra các thông tin được đánh dấu bên dưới.');
      } else if (error.status === 409) {
        // Lần gửi trước đã thành công nhưng mất phản hồi, sau đó nội dung bị sửa.
        setMessage('Yêu cầu gửi trước đó đã được tiếp nhận với nội dung cũ, bộ phận Kinh doanh sẽ liên hệ. Để gửi một yêu cầu khác, hãy bấm Hủy, xóa thông tin rồi nhập lại.');
      } else {
        setMessage(error.payload?.title ?? 'Không thể gửi yêu cầu đăng ký. Vui lòng thử lại.');
      }
    } finally {
      sending.current = false;
      setSubmitting(false);
    }
  }

  function reset() {
    setSubmitKey(newIdempotencyKey());
    setFormData({ ...EMPTY_FORM });
    setErrors({});
    setMessage('');
    setReceipt(null);
    setCancelOpen(false);
  }

  return (
    <div className="space-y-6" aria-busy={submitting}>
      <div>
        <h1 className="text-2xl font-heading font-bold text-[#0F172A] tracking-tight">Đăng ký sử dụng dịch vụ</h1>
        <p className="text-sm text-[#475569] mt-1">
          Gửi thông tin doanh nghiệp và nhu cầu dịch vụ. Bạn không cần tài khoản để gửi yêu cầu.
        </p>
      </div>

      <div aria-live="polite" className="space-y-4">
        {message && (
          <div role="alert">
            <AlertBanner type="error" title="Chưa thể gửi yêu cầu" message={message} />
          </div>
        )}
        {receipt && (
          <AlertBanner type="success" title="Đã tiếp nhận yêu cầu đăng ký"
            message={`Mã yêu cầu của bạn là ${receipt.requestCode}. Bộ phận Kinh doanh sẽ liên hệ để làm việc.`}>
            <div className="mt-3">
              <Button variant="secondary" size="sm" onClick={reset}>Gửi yêu cầu khác</Button>
            </div>
          </AlertBanner>
        )}
      </div>

      {!receipt && (
        <form noValidate onSubmit={submit} className="space-y-6 max-w-4xl">
          {FIELD_GROUPS.map((group) => (
            <Card key={group.title} title={group.title} subtitle={group.subtitle}>
              <div className="grid grid-cols-1 md:grid-cols-2 gap-5">
                {group.fields.map(({ name, label, wide, ...props }) => (
                  <InputField key={name} name={name} label={label} {...props}
                    className={wide ? 'md:col-span-2' : ''} value={formData[name]}
                    error={errors[name]} disabled={submitting} onChange={(event) => changeField(name, event.target.value)} />
                ))}
              </div>
            </Card>
          ))}
          <Card title="Nhu cầu dịch vụ" subtitle="Dịch vụ cần sử dụng, khối lượng và thời gian dự kiến.">
            <TextareaField name="serviceNeeds" label="Nhu cầu dịch vụ" required rows={5} maxLength={2000}
              value={formData.serviceNeeds} error={errors.serviceNeeds} disabled={submitting}
              onChange={(event) => changeField('serviceNeeds', event.target.value)} />
          </Card>
          <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 flex flex-wrap items-center justify-between gap-4">
            <p className="text-sm text-[#475569]">Dấu * thể hiện thông tin bắt buộc.</p>
            <div className="flex gap-3">
              <Button variant="secondary" disabled={submitting} onClick={() => setCancelOpen(true)}>Hủy</Button>
              <Button type="submit" icon={Send} disabled={submitting}>{submitting ? 'Đang gửi…' : 'Gửi yêu cầu đăng ký'}</Button>
            </div>
          </div>
        </form>
      )}

      <Modal isOpen={cancelOpen} onClose={() => setCancelOpen(false)} title="Hủy yêu cầu đăng ký?"
        footer={<><Button variant="secondary" onClick={() => setCancelOpen(false)}>Ở lại</Button><Button variant="destructive" onClick={reset}>Xóa thông tin</Button></>}>
        <p className="text-sm text-[#475569]">Thông tin đã nhập sẽ bị xóa và không có yêu cầu nào được gửi.</p>
      </Modal>
    </div>
  );
}
