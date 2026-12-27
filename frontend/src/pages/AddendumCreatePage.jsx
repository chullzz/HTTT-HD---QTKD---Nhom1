import React, { useEffect, useRef, useState } from 'react';
import { ArrowLeft, AlertCircle, FileText, Paperclip, X } from 'lucide-react';
import Card from '../components/ui/Card';
import DateField, { dmyToIso, isoToDmy } from '../components/ui/DateField';
import TextareaField from '../components/ui/TextareaField';
import Button from '../components/ui/Button';
import AlertBanner from '../components/ui/AlertBanner';
import { apiFetch, ApiError } from '../services/api';
import { ADDENDUM_CHANGE_TYPE_LABELS } from '../data/contractStatus';
import { showToast } from '../services/feedback';
import { takePickedFiles } from '../services/attachmentPicker';

// Giữ khớp với AttachmentRules ở backend (backend vẫn kiểm tra lại).
const ALLOWED_EXTENSIONS = ['.pdf', '.doc', '.docx', '.xls', '.xlsx', '.png', '.jpg', '.jpeg'];

const EMPTY_FORM = { changeTypes: [], content: '', effectiveDate: '', newEndDate: '', newPaymentTerms: '' };

// Tạo Phụ lục Nháp (UC-25) hoặc Chỉnh sửa Phụ lục chưa duyệt (UC-26). Hợp đồng gốc không đổi.
export default function AddendumCreatePage({ contractId, addendumId, onBack, onSaved }) {
  const isEdit = Boolean(addendumId);
  const [contract, setContract] = useState(null);
  const [addendum, setAddendum] = useState(null);
  const [loadError, setLoadError] = useState(null);
  const [form, setForm] = useState(EMPTY_FORM);
  const [files, setFiles] = useState([]);
  const [removedIds, setRemovedIds] = useState([]);
  const [errors, setErrors] = useState({});
  const [submitting, setSubmitting] = useState(false);
  // Lưu lại cùng nội dung (mạng chập chờn) dùng lại khóa cũ để backend không tạo Phụ lục thứ hai (UC-25 A4.2).
  const replay = useRef(null);

  useEffect(() => {
    let cancelled = false;
    setLoadError(null);

    if (isEdit) {
      apiFetch(`/api/v1/contracts/${addendumId}`)
        .then(async (detail) => {
          if (cancelled) return;
          if (!detail.isAddendum || !detail.parentContract) {
            setLoadError('Hồ sơ này không phải phụ lục hợp đồng.');
            return;
          }
          const parent = await apiFetch(`/api/v1/contracts/${detail.parentContract.id}`);
          if (cancelled) return;
          setAddendum(detail);
          setContract(parent);
          setForm({
            changeTypes: detail.changeTypes ?? [],
            content: detail.serviceTerms ?? '',
            effectiveDate: isoToDmy(detail.startDate),
            newEndDate: detail.endDate ? isoToDmy(detail.endDate) : '',
            newPaymentTerms: detail.paymentTerms ?? '',
          });
          setRemovedIds([]);
          setFiles([]);
        })
        .catch(() => { if (!cancelled) setLoadError('Không tìm thấy phụ lục hoặc bạn không có quyền xem.'); });
      return () => { cancelled = true; };
    }

    apiFetch(`/api/v1/contracts/${contractId}`)
      .then(detail => { if (!cancelled) setContract(detail); })
      .catch(() => { if (!cancelled) setLoadError('Không tìm thấy hợp đồng hoặc bạn không có quyền xem.'); });
    return () => { cancelled = true; };
  }, [contractId, addendumId, isEdit]);

  const setField = (field, value) => {
    setForm(prev => ({ ...prev, [field]: value }));
    setErrors(prev => ({ ...prev, [field]: undefined }));
  };

  const toggleChangeType = (type) => setField('changeTypes', form.changeTypes.includes(type)
    ? form.changeTypes.filter(t => t !== type)
    : [...form.changeTypes, type]);

  const handlePickFiles = (event) => {
    const picked = takePickedFiles(event.target);
    if (picked.length === 0) return;
    setFiles(prev => [...prev, ...picked]);
    setErrors(prev => ({ ...prev, files: undefined }));
  };

  const hasTerm = form.changeTypes.includes('Term');
  const hasPaymentTerms = form.changeTypes.includes('PaymentTerms');

  const validate = () => {
    const found = {};
    if (form.changeTypes.length === 0) found.changeTypes = 'Vui lòng chọn ít nhất một nội dung thay đổi.';
    if (!form.content.trim()) found.content = 'Vui lòng nhập nội dung thay đổi.';
    const effective = dmyToIso(form.effectiveDate);
    if (!effective) found.effectiveDate = 'Vui lòng nhập ngày hiệu lực (DD/MM/YYYY).';
    else if (effective < contract.startDate) found.effectiveDate = 'Ngày hiệu lực của phụ lục không được trước ngày hiệu lực của hợp đồng gốc.';
    if (hasTerm) {
      const end = dmyToIso(form.newEndDate);
      if (!end) found.newEndDate = 'Vui lòng nhập ngày kết thúc mới (DD/MM/YYYY).';
      else if (end <= contract.endDate) found.newEndDate = 'Ngày kết thúc mới phải sau ngày kết thúc hiện tại của hợp đồng.';
    }
    if (hasPaymentTerms && !form.newPaymentTerms.trim()) found.newPaymentTerms = 'Vui lòng nhập điều khoản thanh toán mới.';
    return found;
  };

  const handleSubmit = async (event) => {
    event.preventDefault();
    if (submitting) return;
    const found = validate();
    setErrors(found);
    if (Object.keys(found).length > 0) return;

    const body = new FormData();
    form.changeTypes.forEach(type => body.append('changeTypes', type));
    body.append('content', form.content.trim());
    body.append('effectiveDate', dmyToIso(form.effectiveDate));
    if (hasTerm) body.append('newEndDate', dmyToIso(form.newEndDate));
    if (hasPaymentTerms) body.append('newPaymentTerms', form.newPaymentTerms.trim());
    files.forEach(file => body.append('files', file));

    setSubmitting(true);
    try {
      if (isEdit) {
        body.append('version', addendum.version);
        removedIds.forEach(id => body.append('removedAttachmentIds', id));
        const updated = await apiFetch(`/api/v1/contracts/${addendumId}/addendum`, {
          method: 'PUT', body,
        });
        showToast({ title: 'Đã lưu phụ lục.' });
        onSaved(updated);
        return;
      }

      const signature = JSON.stringify([form, files.map(f => [f.name, f.size, f.lastModified])]);
      if (replay.current?.signature !== signature) replay.current = { signature, key: crypto.randomUUID() };

      const created = await apiFetch(`/api/v1/contracts/${contractId}/addenda`, {
        method: 'POST', body, headers: { 'Idempotency-Key': replay.current.key },
      });
      showToast({ title: 'Đã tạo phụ lục.' });
      onSaved(created);
    } catch (error) {
      if (isEdit && error instanceof ApiError && error.status === 409) {
        showToast({ type: 'error', title: 'Chưa thể lưu phụ lục', message: error.message });
        const latest = await apiFetch(`/api/v1/contracts/${addendumId}`).catch(() => null);
        if (latest) {
          setAddendum(latest);
          setForm({
            changeTypes: latest.changeTypes ?? [],
            content: latest.serviceTerms ?? '',
            effectiveDate: isoToDmy(latest.startDate),
            newEndDate: latest.endDate ? isoToDmy(latest.endDate) : '',
            newPaymentTerms: latest.paymentTerms ?? '',
          });
          setFiles([]);
          setRemovedIds([]);
        }
      } else if (error instanceof ApiError && error.status === 400 && Object.keys(error.errors).length > 0) {
        setErrors(error.errors);
        showToast({ type: 'error', title: 'Chưa thể lưu phụ lục', message: 'Vui lòng kiểm tra các ô báo lỗi.' });
      } else {
        showToast({ type: 'error', title: 'Chưa thể lưu phụ lục', message: error instanceof ApiError ? error.message : 'Vui lòng thử lại.' });
      }
    } finally {
      setSubmitting(false);
    }
  };

  if (loadError) return <AlertBanner type="error" title={isEdit ? 'Chưa thể sửa phụ lục' : 'Chưa thể tạo phụ lục'} message={loadError} />;
  if (!contract || (isEdit && !addendum)) return <p className="text-sm text-[#64748B]">Đang tải dữ liệu...</p>;

  const keptAttachments = isEdit ? addendum.attachments.filter(a => !removedIds.includes(a.id)) : [];

  return (
    <form onSubmit={handleSubmit} className="space-y-6" noValidate>
      <div>
        <button type="button" onClick={onBack} className="flex items-center text-sm font-medium text-[#475569] hover:text-[#0F172A] mb-3">
          <ArrowLeft size={16} className="mr-2" />
          <span>{isEdit ? `Phụ lục ${addendum.code}` : `Hợp đồng ${contract.code}`}</span>
        </button>
        <h1 className="text-2xl font-heading font-bold text-[#0F172A] tracking-tight">
          {isEdit ? `Chỉnh sửa phụ lục ${addendum.code}` : 'Tạo phụ lục hợp đồng'}
        </h1>
        <p className="text-sm text-[#475569] mt-1">
          {contract.name} · hiệu lực {isoToDmy(contract.startDate)} – {isoToDmy(contract.endDate)}. Hợp đồng gốc giữ nguyên cho tới khi phụ lục có hiệu lực.
        </p>
      </div>

      {isEdit && addendum.status === 'RevisionRequested' && addendum.revisionReason && (
        <AlertBanner type="warning" title="Góp ý của người duyệt" message={addendum.revisionReason} />
      )}

      <Card title="Nội dung thay đổi">
        <div className="space-y-5">
          <div>
            <p className="text-sm font-medium text-[#475569] mb-2">Loại thay đổi <span className="text-red-500">*</span></p>
            <div className="flex flex-wrap gap-4">
              {Object.entries(ADDENDUM_CHANGE_TYPE_LABELS).map(([type, label]) => (
                <label key={type} className="flex items-center gap-2 text-sm text-[#0F172A]">
                  <input type="checkbox" checked={form.changeTypes.includes(type)} onChange={() => toggleChangeType(type)} />
                  {label}
                </label>
              ))}
            </div>
            {errors.changeTypes && <FieldError message={errors.changeTypes} />}
          </div>

          <TextareaField
            label="Nội dung thay đổi"
            required
            rows={4}
            value={form.content}
            onChange={e => setField('content', e.target.value)}
            error={errors.content}
          />

          <div className="grid grid-cols-1 md:grid-cols-2 gap-5">
            <DateField
              label="Ngày hiệu lực"
              required
              value={form.effectiveDate}
              onChange={text => setField('effectiveDate', text)}
              min={contract.startDate}
              error={errors.effectiveDate}
            />
            {hasTerm && (
              <DateField
                label="Ngày kết thúc mới"
                required
                value={form.newEndDate}
                onChange={text => setField('newEndDate', text)}
                error={errors.newEndDate}
              />
            )}
          </div>

          {hasPaymentTerms && (
            <TextareaField
              label="Điều khoản thanh toán mới"
              required
              rows={3}
              value={form.newPaymentTerms}
              onChange={e => setField('newPaymentTerms', e.target.value)}
              error={errors.newPaymentTerms}
            />
          )}

          {(form.changeTypes.includes('UnitPrice') || form.changeTypes.includes('AddService')) && (
            <p className="text-xs text-[#64748B]">Đơn giá và dịch vụ bổ sung được lập ở phiên bản bảng giá mới gắn với phụ lục.</p>
          )}
        </div>
      </Card>

      <Card title="Tệp đính kèm" subtitle={`Không bắt buộc khi lưu nháp, cần ít nhất một tệp để gửi duyệt. Định dạng ${ALLOWED_EXTENSIONS.join(', ')}.`}>
        <div className="space-y-3">
          {keptAttachments.length > 0 && (
            <div className="space-y-2 border-b border-[#F1F5F9] pb-3">
              {keptAttachments.map((file) => (
                <div key={file.id} className="flex items-center justify-between text-sm text-[#0F172A]">
                  <span className="truncate">{file.fileName}</span>
                  <button
                    type="button"
                    aria-label={`Bỏ tệp ${file.fileName}`}
                    onClick={() => setRemovedIds(prev => [...prev, file.id])}
                    className="text-[#64748B] hover:text-[#BE123C]"
                  >
                    <X size={15} />
                  </button>
                </div>
              ))}
            </div>
          )}
          <label className="inline-flex items-center h-10 px-4 rounded border border-[#CBD5E1] bg-white text-sm font-semibold text-[#0F172A] cursor-pointer hover:bg-[#F8FAFC]">
            <Paperclip size={16} className="mr-2" />
            Chọn tệp
            <input
              type="file"
              multiple
              accept={ALLOWED_EXTENSIONS.join(',')}
              className="hidden"
              onChange={handlePickFiles}
            />
          </label>
          {files.map((file, index) => (
            <div key={`${file.name}-${index}`} className="flex items-center justify-between text-sm text-[#0F172A]">
              <span className="truncate">{file.name}</span>
              <button type="button" aria-label={`Gỡ tệp ${file.name}`} onClick={() => setFiles(prev => prev.filter((_, i) => i !== index))}>
                <X size={15} />
              </button>
            </div>
          ))}
          {errors.files && <FieldError message={errors.files} />}
        </div>
      </Card>

      <div className="flex justify-end gap-3">
        <Button variant="secondary" onClick={onBack} disabled={submitting}>Hủy</Button>
        <Button type="submit" variant="primary" icon={FileText} disabled={submitting}>
          {submitting ? 'Đang lưu...' : isEdit ? 'Lưu thay đổi' : 'Lưu nháp'}
        </Button>
      </div>
    </form>
  );
}

function FieldError({ message }) {
  return (
    <p className="flex items-center text-xs text-[#BE123C] mt-1.5">
      <AlertCircle size={13} className="mr-1 shrink-0" />
      <span>{message}</span>
    </p>
  );
}
