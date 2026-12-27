import React, { useEffect, useState } from 'react';
import { Save } from 'lucide-react';
import Modal from '../ui/Modal';
import Button from '../ui/Button';
import AlertBanner from '../ui/AlertBanner';
import InputField from '../ui/InputField';
import DateField, { dmyToIso, isoToDmy } from '../ui/DateField';
import { apiFetch } from '../../services/api';
import { formatQuantity, parseQuantityInput } from '../../services/productionVolume';

function readFieldError(value) {
  if (Array.isArray(value)) return value[0] ?? '';
  return typeof value === 'string' ? value : '';
}

export default function AdjustVolumeModal({ isOpen, onClose, volume, onAdjusted, onConflict }) {
  const [quantity, setQuantity] = useState('');
  const [documentNumber, setDocumentNumber] = useState('');
  const [documentDate, setDocumentDate] = useState('');
  const [reason, setReason] = useState('');
  const [files, setFiles] = useState([]);
  const [fileInputKey, setFileInputKey] = useState(0);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const [fieldErrors, setFieldErrors] = useState({});
  const [activeVolume, setActiveVolume] = useState(volume);

  useEffect(() => {
    if (!isOpen || !volume) return;
    setActiveVolume(volume);
    setQuantity(String(volume.quantity ?? '').replace('.', ','));
    setDocumentNumber(volume.documentNumber ?? '');
    setDocumentDate(volume.documentDate ? isoToDmy(volume.documentDate) : '');
    setReason('');
    setFiles([]);
    setFileInputKey((k) => k + 1);
    setError('');
    setFieldErrors({});
  }, [isOpen, volume]);

  const handleSubmit = async (event) => {
    event.preventDefault();
    if (!activeVolume || saving) return;

    const localErrors = {};
    const parsed = parseQuantityInput(quantity);
    if (parsed.error) {
      localErrors.quantity = parsed.error;
    } else if (parsed.value === '' || parsed.value === null || Number(parsed.value) < 0) {
      localErrors.quantity = 'Số lượng không được âm.';
    }

    if (!documentNumber.trim()) {
      localErrors.documentNumber = 'Vui lòng nhập số chứng từ.';
    }

    const docDateIso = documentDate.trim() ? dmyToIso(documentDate) : '';
    if (documentDate.trim() && !docDateIso) {
      localErrors.documentDate = 'Ngày chứng từ không đúng định dạng DD/MM/YYYY.';
    }

    if (!reason.trim()) {
      localErrors.adjustmentReason = 'Vui lòng nhập lý do điều chỉnh sản lượng.';
    }

    if (Object.keys(localErrors).length > 0) {
      setFieldErrors(localErrors);
      setError('Vui lòng kiểm tra lại thông tin điều chỉnh.');
      return;
    }

    setSaving(true);
    setError('');
    setFieldErrors({});

    try {
      const formData = new FormData();
      formData.append('quantity', parsed.value);
      formData.append('documentNumber', documentNumber.trim());
      if (docDateIso) formData.append('documentDate', docDateIso);
      formData.append('adjustmentReason', reason.trim());
      formData.append('expectedAdjustedAt', activeVolume.adjustedAt ?? activeVolume.createdAt ?? '');
      for (const file of files) {
        formData.append('files', file);
      }

      const result = await apiFetch(`/api/v1/production-volumes/${activeVolume.id}`, {
        method: 'PUT',
        body: formData,
      });

      if (onAdjusted) onAdjusted(result);
    } catch (err) {
      if (err?.status === 409) {
        const conflictReason = err?.payload?.reason;
        if (conflictReason === 'VolumeConflict') {
          try {
            const fresh = await apiFetch(`/api/v1/production-volumes/${activeVolume.id}`);
            setActiveVolume(fresh);
            setQuantity(String(fresh.quantity ?? '').replace('.', ','));
            setDocumentNumber(fresh.documentNumber ?? '');
            setDocumentDate(fresh.documentDate ? isoToDmy(fresh.documentDate) : '');
            setError('Bản ghi sản lượng vừa được cập nhật. Hệ thống đã tải lại số liệu mới nhất, vui lòng kiểm tra trước khi lưu.');
            onConflict?.(fresh, conflictReason);
          } catch {
            setError(err?.message ?? 'Bản ghi sản lượng vừa được cập nhật. Vui lòng đóng hộp thoại và làm mới danh sách.');
            onConflict?.(null, conflictReason);
          }
          return;
        }
        if (conflictReason === 'PeriodLocked') {
          setError(err?.message ?? 'Kỳ sản lượng đã bị khóa.');
          onConflict?.(null, conflictReason);
          return;
        }
      }

      setError(err?.message ?? 'Không thể lưu điều chỉnh sản lượng.');
      setFieldErrors(err?.errors ?? err?.payload?.errors ?? {});
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal
      isOpen={isOpen}
      onClose={() => {
        if (!saving) onClose();
      }}
      title="Điều chỉnh số liệu sản lượng"
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={saving}>
            Hủy
          </Button>
          <Button type="submit" form="adjust-volume-form" icon={Save} disabled={saving}>
            {saving ? 'Đang lưu…' : 'Lưu điều chỉnh'}
          </Button>
        </>
      }
    >
      {activeVolume && (
        <form id="adjust-volume-form" onSubmit={handleSubmit} className="space-y-4 text-sm">
          {error && <AlertBanner type="error" title="Không thể lưu điều chỉnh" message={error} />}

          <div className="rounded-lg border border-[#E2E8F0] bg-[#F8FAFC] p-3 grid grid-cols-1 sm:grid-cols-2 gap-2 text-xs">
            <div>
              <span className="text-[#64748B]">Dịch vụ: </span>
              <strong className="text-[#0F172A]">{activeVolume.serviceCode} — {activeVolume.serviceName}</strong>
            </div>
            <div>
              <span className="text-[#64748B]">Ngày phát sinh: </span>
              <strong className="text-[#0F172A] tabular-nums">{isoToDmy(activeVolume.occurrenceDate)}</strong>
            </div>
            <div>
              <span className="text-[#64748B]">Số lượng hiện tại: </span>
              <strong className="text-[#0F172A] tabular-nums">
                {formatQuantity(activeVolume.quantity)} {activeVolume.unit}
              </strong>
            </div>
            {activeVolume.previousQuantity != null && (
              <div>
                <span className="text-[#64748B]">Số cũ trước lần sửa gần nhất: </span>
                <strong className="text-[#475569] tabular-nums">
                  {formatQuantity(activeVolume.previousQuantity)} {activeVolume.unit}
                </strong>
              </div>
            )}
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <InputField
              label={`Số lượng mới (${activeVolume.unit})`}
              required
              tabular
              placeholder="Ví dụ: 12,5"
              value={quantity}
              onChange={(e) => setQuantity(e.target.value)}
              error={readFieldError(fieldErrors.quantity)}
            />

            <InputField
              label="Số chứng từ"
              required
              maxLength={100}
              value={documentNumber}
              onChange={(e) => setDocumentNumber(e.target.value)}
              error={readFieldError(fieldErrors.documentNumber)}
            />
          </div>

          <div>
            <label className="block text-xs font-semibold text-[#334155] mb-1">Ngày chứng từ (DD/MM/YYYY)</label>
            <DateField value={documentDate} onChange={setDocumentDate} />
            {readFieldError(fieldErrors.documentDate) && (
              <p className="mt-1 text-xs text-[#BE123C]">{readFieldError(fieldErrors.documentDate)}</p>
            )}
          </div>

          <div>
            <label className="block text-xs font-semibold text-[#334155] mb-1">
              Lý do điều chỉnh <span className="text-red-500">*</span>
            </label>
            <textarea
              rows={3}
              required
              maxLength={500}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              placeholder="Nêu rõ lý do điều chỉnh số liệu (bắt buộc)..."
              className="w-full rounded border border-[#CBD5E1] px-3 py-2 text-sm text-[#0F172A] outline-none focus:border-[#0284C7] focus:ring-1 focus:ring-[#0284C7]"
            />
            {readFieldError(fieldErrors.adjustmentReason) && (
              <p className="mt-1 text-xs text-[#BE123C]">{readFieldError(fieldErrors.adjustmentReason)}</p>
            )}
          </div>

          <div>
            <label className="block text-xs font-semibold text-[#334155] mb-1">
              Bổ sung tệp chứng từ mới (tùy chọn)
            </label>
            <input
              key={fileInputKey}
              type="file"
              multiple
              onChange={(e) => setFiles(Array.from(e.target.files ?? []))}
              className="text-xs text-[#475569]"
            />
            {readFieldError(fieldErrors.files) && (
              <p className="mt-1 text-xs text-[#BE123C]">{readFieldError(fieldErrors.files)}</p>
            )}
          </div>
        </form>
      )}
    </Modal>
  );
}
