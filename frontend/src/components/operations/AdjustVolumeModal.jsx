import React, { useEffect, useState } from 'react';
import { Save } from 'lucide-react';
import Modal from '../ui/Modal';
import Button from '../ui/Button';
import AlertBanner from '../ui/AlertBanner';
import DateField, { dmyToIso, isoToDmy } from '../ui/DateField';
import { apiFetch } from '../../services/api';
import { formatQuantity, parseQuantityInput } from '../../services/productionVolume';

const inputClass = 'w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-sm text-[#0F172A] outline-none focus:border-[#0284C7] focus:ring-1 focus:ring-[#0284C7]';

export default function AdjustVolumeModal({ isOpen, onClose, volume, onAdjusted }) {
  const [quantity, setQuantity] = useState('');
  const [documentNumber, setDocumentNumber] = useState('');
  const [documentDate, setDocumentDate] = useState('');
  const [reason, setReason] = useState('');
  const [files, setFiles] = useState([]);
  const [fileInputKey, setFileInputKey] = useState(0);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const [fieldErrors, setFieldErrors] = useState({});

  useEffect(() => {
    if (!isOpen || !volume) return;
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
    if (!volume || saving) return;

    const localErrors = {};
    const parsed = parseQuantityInput(quantity);
    if (parsed.error) {
      localErrors.quantity = [parsed.error];
    } else if (!parsed.value || Number(parsed.value) <= 0) {
      localErrors.quantity = ['Số lượng phải lớn hơn 0.'];
    }

    if (!documentNumber.trim()) {
      localErrors.documentNumber = ['Vui lòng nhập số chứng từ.'];
    }

    const docDateIso = documentDate.trim() ? dmyToIso(documentDate) : '';
    if (documentDate.trim() && !docDateIso) {
      localErrors.documentDate = ['Ngày chứng từ không đúng định dạng DD/MM/YYYY.'];
    }

    if (!reason.trim()) {
      localErrors.adjustmentReason = ['Vui lòng nhập lý do điều chỉnh sản lượng.'];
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
      formData.append('expectedAdjustedAt', volume.adjustedAt ?? volume.createdAt ?? '');
      for (const file of files) {
        formData.append('files', file);
      }

      const result = await apiFetch(`/api/v1/production-volumes/${volume.id}`, {
        method: 'PUT',
        body: formData,
      });

      if (onAdjusted) onAdjusted(result);
    } catch (err) {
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
      {volume && (
        <form id="adjust-volume-form" onSubmit={handleSubmit} className="space-y-4 text-sm">
          {error && <AlertBanner type="error" title="Không thể lưu điều chỉnh" message={error} />}

          <div className="rounded-lg border border-[#E2E8F0] bg-[#F8FAFC] p-3 grid grid-cols-1 sm:grid-cols-2 gap-2 text-xs">
            <div>
              <span className="text-[#64748B]">Dịch vụ: </span>
              <strong className="text-[#0F172A]">{volume.serviceCode} — {volume.serviceName}</strong>
            </div>
            <div>
              <span className="text-[#64748B]">Ngày phát sinh: </span>
              <strong className="text-[#0F172A] tabular-nums">{isoToDmy(volume.occurrenceDate)}</strong>
            </div>
            <div>
              <span className="text-[#64748B]">Số lượng hiện tại: </span>
              <strong className="text-[#0F172A] tabular-nums">
                {formatQuantity(volume.quantity)} {volume.unit}
              </strong>
            </div>
            {volume.previousQuantity != null && (
              <div>
                <span className="text-[#64748B]">Số cũ trước lần sửa gần nhất: </span>
                <strong className="text-[#475569] tabular-nums">
                  {formatQuantity(volume.previousQuantity)} {volume.unit}
                </strong>
              </div>
            )}
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-semibold text-[#334155] mb-1">
                Số lượng mới ({volume.unit}) <span className="text-red-500">*</span>
              </label>
              <input
                type="text"
                required
                value={quantity}
                onChange={(e) => setQuantity(e.target.value)}
                className={`${inputClass} tabular-nums`}
                placeholder="Ví dụ: 12,5"
              />
              {fieldErrors.quantity?.[0] && (
                <p className="mt-1 text-xs text-[#BE123C]">{fieldErrors.quantity[0]}</p>
              )}
            </div>

            <div>
              <label className="block text-xs font-semibold text-[#334155] mb-1">
                Số chứng từ <span className="text-red-500">*</span>
              </label>
              <input
                type="text"
                required
                maxLength={100}
                value={documentNumber}
                onChange={(e) => setDocumentNumber(e.target.value)}
                className={inputClass}
              />
              {fieldErrors.documentNumber?.[0] && (
                <p className="mt-1 text-xs text-[#BE123C]">{fieldErrors.documentNumber[0]}</p>
              )}
            </div>
          </div>

          <div>
            <label className="block text-xs font-semibold text-[#334155] mb-1">Ngày chứng từ (DD/MM/YYYY)</label>
            <DateField value={documentDate} onChange={setDocumentDate} />
            {fieldErrors.documentDate?.[0] && (
              <p className="mt-1 text-xs text-[#BE123C]">{fieldErrors.documentDate[0]}</p>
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
            {fieldErrors.adjustmentReason?.[0] && (
              <p className="mt-1 text-xs text-[#BE123C]">{fieldErrors.adjustmentReason[0]}</p>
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
            {fieldErrors.files?.[0] && (
              <p className="mt-1 text-xs text-[#BE123C]">{fieldErrors.files[0]}</p>
            )}
          </div>
        </form>
      )}
    </Modal>
  );
}
