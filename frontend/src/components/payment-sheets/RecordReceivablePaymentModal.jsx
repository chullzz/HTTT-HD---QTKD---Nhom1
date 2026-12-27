import React, { useEffect, useId, useRef, useState } from 'react';
import { AlertCircle, Paperclip, Save, X } from 'lucide-react';
import AlertBanner from '../ui/AlertBanner';
import Button from '../ui/Button';
import DateField, { dmyToIso, isoToDmy } from '../ui/DateField';
import InputField from '../ui/InputField';
import Modal from '../ui/Modal';
import TextareaField from '../ui/TextareaField';
import useInvalidField from '../../hooks/useInvalidField';
import { ApiError } from '../../services/api';
import { takePickedFiles } from '../../services/attachmentPicker';
import { formatCurrencyAmount } from '../../services/customerPortalBilling';
import { parseMoney } from '../../services/priceFormatting';
import { recordReceivablePayment } from '../../services/receivablePaymentApi';
import { PAYMENT_METHOD_LABELS, vietnamDay } from '../../services/receivables';

const ALLOWED_EXTENSIONS = ['.pdf', '.doc', '.docx', '.xls', '.xlsx', '.png', '.jpg', '.jpeg'];
const MAX_FILES = 10;
const MAX_FILE_BYTES = 10 * 1024 * 1024;

const emptyForm = () => ({
  amount: '', paidAt: isoToDmy(vietnamDay()), method: 'BankTransfer', documentNumber: '', note: '',
});

function findAmountError(text, remaining) {
  if (!text.trim()) return 'Vui lòng nhập số tiền.';
  const amount = parseMoney(text);
  if (!amount) return 'Số tiền không hợp lệ. Ví dụ: 1.500.000 hoặc 1.500.000,50.';
  if (Number(amount) <= 0) return 'Số tiền phải lớn hơn 0.';
  return Number(amount) > remaining ? `Số tiền vượt số còn nợ ${formatCurrencyAmount(remaining)} VND.` : '';
}

function findPaidAtError(text) {
  if (!text.trim()) return 'Vui lòng nhập ngày thanh toán.';
  const iso = dmyToIso(text);
  if (!iso) return 'Ngày thanh toán không đúng định dạng DD/MM/YYYY.';
  return iso > vietnamDay() ? 'Ngày thanh toán không được ở tương lai.' : '';
}

function findFilesError(files) {
  if (files.length > MAX_FILES) return `Chỉ được đính kèm tối đa ${MAX_FILES} tệp.`;
  const wrongType = files.find((file) => !ALLOWED_EXTENSIONS.some((ext) => file.name.toLowerCase().endsWith(ext)));
  if (wrongType) return `Tệp ${wrongType.name} sai định dạng cho phép.`;
  const wrongSize = files.find((file) => file.size === 0 || file.size > MAX_FILE_BYTES);
  return wrongSize ? `Tệp ${wrongSize.name} phải có nội dung và không quá 10 MB.` : '';
}

/**
 * UC-45: ghi nhận một lần Khách hàng trả tiền cho khoản Công nợ đang mở.
 * onRecorded nhận { payment, receivable } từ API. onFailed báo số liệu trên trang có thể đã cũ và cần tải lại;
 * trang phải giữ hộp thoại này không bị gỡ trong lúc tải lại, nếu không khóa chống gửi trùng sẽ mất.
 */
export default function RecordReceivablePaymentModal({ receivable, isOpen, onClose, onRecorded, onFailed }) {
  const [form, setForm] = useState(emptyForm);
  const [files, setFiles] = useState([]);
  const [errors, setErrors] = useState({});
  const [error, setError] = useState('');
  const [saving, setSaving] = useState(false);
  // Giữ qua cả lần đóng rồi mở lại: gửi lại đúng nội dung chưa rõ kết quả thì dùng lại khóa cũ để không ghi trùng.
  const pending = useRef(null);
  const methodId = useId();
  const trackSubmit = useInvalidField(errors, saving);

  useEffect(() => {
    if (!isOpen) return;
    setForm(emptyForm());
    setFiles([]);
    setErrors({});
    setError('');
  }, [isOpen]);

  const setField = (name, value) => {
    setForm((current) => ({ ...current, [name]: value }));
    setErrors((current) => ({ ...current, [name]: '' }));
  };

  const changeFiles = (next) => {
    setFiles(next);
    setErrors((current) => ({ ...current, files: '' }));
  };

  const handleClose = () => {
    if (!saving) onClose();
  };

  async function handleSubmit(event) {
    event.preventDefault();
    if (saving) return;
    trackSubmit(event);
    const found = {
      amount: findAmountError(form.amount, receivable.remainingAmount),
      paidAt: findPaidAtError(form.paidAt),
      documentNumber: form.documentNumber.trim() ? '' : 'Vui lòng nhập số chứng từ.',
      files: findFilesError(files),
    };
    const invalid = Object.fromEntries(Object.entries(found).filter(([, message]) => message));
    setErrors(invalid);
    setError('');
    if (Object.keys(invalid).length > 0) return;

    const payment = {
      amount: parseMoney(form.amount),
      paidAt: dmyToIso(form.paidAt),
      method: form.method,
      documentNumber: form.documentNumber.trim(),
      note: form.note.trim(),
    };
    const signature = JSON.stringify([receivable.id, payment, files.map((f) => [f.name, f.size, f.lastModified])]);
    if (pending.current?.signature !== signature) pending.current = { signature, key: crypto.randomUUID() };

    setSaving(true);
    try {
      const result = await recordReceivablePayment(receivable.id, payment, files, pending.current.key);
      pending.current = null;
      onRecorded(result);
    } catch (err) {
      const fieldErrors = err instanceof ApiError ? err.errors : {};
      setErrors(fieldErrors);
      if (Object.keys(fieldErrors).length === 0) {
        setError(err instanceof ApiError
          ? err.message
          : 'Mất kết nối nên chưa rõ kết quả. Hãy bấm Lưu lại, hệ thống không ghi trùng khoản này.');
      }
      if (err.status !== 400 || err.payload?.remainingAmount !== undefined) onFailed?.();
    } finally {
      setSaving(false);
    }
  }

  return (
    <Modal
      isOpen={isOpen}
      onClose={handleClose}
      title="Ghi nhận thanh toán"
      subtitle={`Bảng thanh toán ${receivable.paymentSheetCode} · ${receivable.customerName}`}
      footer={(
        <>
          <Button variant="secondary" disabled={saving} onClick={handleClose}>Hủy</Button>
          <Button type="submit" form={`${methodId}-form`} icon={Save} disabled={saving}>{saving ? 'Đang lưu…' : 'Lưu'}</Button>
        </>
      )}
    >
      <form id={`${methodId}-form`} noValidate onSubmit={handleSubmit} className="space-y-4">
        {error && (
          <div role="alert">
            <AlertBanner type="error" title="Chưa ghi nhận được" message={error} />
          </div>
        )}
        <p className="text-sm text-[#475569]">
          Còn nợ <span className="font-semibold tabular-nums text-[#0F172A]">{formatCurrencyAmount(receivable.remainingAmount)} VND</span>.
          Có thể ghi nhận một phần, nhiều lần.
        </p>

        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <InputField
            label="Số tiền (VND)" name="amount" required tabular disabled={saving}
            value={form.amount} error={errors.amount} onChange={(e) => setField('amount', e.target.value)}
          />
          <DateField
            label="Ngày thanh toán" name="paidAt" required max={vietnamDay()} disabled={saving}
            value={form.paidAt} error={errors.paidAt} onChange={(value) => setField('paidAt', value)}
          />
          <div className="flex flex-col gap-1.5">
            <label htmlFor={methodId} className="text-sm font-medium text-[#475569]">
              Phương thức <span className="text-red-500">*</span>
            </label>
            <select
              id={methodId} name="method" value={form.method} disabled={saving}
              onChange={(e) => setField('method', e.target.value)}
              className="h-10 w-full rounded border border-[#CBD5E1] bg-white px-3 text-sm text-[#0F172A] outline-none focus:border-[#0284C7] focus:ring-1 focus:ring-[#0284C7]"
            >
              {Object.entries(PAYMENT_METHOD_LABELS).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
            </select>
            {errors.method && <p className="text-xs text-[#BE123C]">{errors.method}</p>}
          </div>
          <InputField
            label="Số chứng từ" name="documentNumber" required maxLength={100} disabled={saving}
            value={form.documentNumber} error={errors.documentNumber} onChange={(e) => setField('documentNumber', e.target.value)}
          />
        </div>

        <TextareaField
          label="Ghi chú" name="note" rows={2} maxLength={1000} disabled={saving}
          value={form.note} error={errors.note} onChange={(e) => setField('note', e.target.value)}
        />

        <div className="space-y-2">
          <label className="inline-flex h-10 cursor-pointer items-center rounded border border-[#CBD5E1] bg-white px-4 text-sm font-semibold text-[#0F172A] focus-within:ring-1 focus-within:ring-[#0284C7] hover:bg-[#F8FAFC]">
            <Paperclip size={16} className="mr-2" />
            Chọn tệp chứng từ
            <input
              type="file" multiple accept={ALLOWED_EXTENSIONS.join(',')} disabled={saving} className="sr-only"
              onChange={(e) => changeFiles([...files, ...takePickedFiles(e.target)])}
            />
          </label>
          {files.map((file, index) => (
            <div key={`${index}-${file.name}`} className="flex items-center justify-between gap-3 text-sm text-[#0F172A]">
              <span className="truncate">{file.name}</span>
              <button
                type="button" aria-label={`Gỡ tệp ${file.name}`} disabled={saving} className="text-[#64748B] hover:text-[#BE123C]"
                onClick={() => changeFiles(files.filter((_, i) => i !== index))}
              >
                <X size={15} />
              </button>
            </div>
          ))}
          {errors.files && (
            <p className="flex items-center text-xs text-[#BE123C]">
              <AlertCircle size={13} className="mr-1 shrink-0" />
              <span>{errors.files}</span>
            </p>
          )}
          <p className="text-xs text-[#64748B]">
            Không bắt buộc, tối đa {MAX_FILES} tệp, mỗi tệp 10 MB. Khách hàng xem được số chứng từ, ghi chú và tệp ở Cổng khách hàng.
          </p>
        </div>
      </form>
    </Modal>
  );
}
