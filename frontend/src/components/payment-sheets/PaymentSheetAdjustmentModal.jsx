import React, { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router';
import { Save } from 'lucide-react';
import AlertBanner from '../ui/AlertBanner';
import Button from '../ui/Button';
import Modal from '../ui/Modal';
import TextareaField from '../ui/TextareaField';
import { showToast } from '../../services/feedback';
import { ADJUSTMENT_KIND_LABELS } from '../../services/paymentSheetActions';
import { createPaymentSheetAdjustment, previewPaymentSheetAdjustment } from '../../services/paymentSheetApi';

const KIND_HINTS = {
  Adjustment: 'Tính lại số lượng từ sản lượng đã đối soát lại; đơn giá và thuế giữ theo bảng gốc.',
  Cancellation: 'Hủy toàn bộ bảng gốc; hồ sơ hủy không có dòng dịch vụ, tổng tiền bằng 0.',
};

/** UC-43: lập Hồ sơ điều chỉnh / hủy ở trạng thái Nháp; bảng gốc giữ nguyên. */
export default function PaymentSheetAdjustmentModal({ sheet, isOpen, onClose, onCreated, renderPreview }) {
  const [kind, setKind] = useState('Adjustment');
  const [reason, setReason] = useState('');
  const [reasonError, setReasonError] = useState('');
  const [preview, setPreview] = useState(null);
  const [error, setError] = useState(null);
  const [saving, setSaving] = useState(false);
  const replay = useRef(null);

  useEffect(() => {
    if (!isOpen) return;
    setKind('Adjustment');
    setReason('');
    setReasonError('');
  }, [isOpen]);

  useEffect(() => {
    if (!isOpen) return undefined;
    let active = true;
    setPreview(null);
    setError(null);
    previewPaymentSheetAdjustment(sheet.id, kind)
      .then((data) => active && setPreview(data))
      .catch((err) => active && setError(err));
    return () => {
      active = false;
    };
  }, [isOpen, sheet.id, kind]);

  async function handleSave() {
    const trimmed = reason.trim();
    if (!trimmed) {
      setReasonError('Vui lòng nhập lý do.');
      return;
    }
    // Giữ nguyên khóa khi bấm lưu lại cùng nội dung; nội dung đổi thì sinh khóa mới.
    const signature = JSON.stringify([sheet.id, kind, trimmed]);
    if (replay.current?.signature !== signature) replay.current = { signature, key: crypto.randomUUID() };
    setSaving(true);
    setError(null);
    try {
      onCreated(await createPaymentSheetAdjustment(sheet.id, { adjustmentKind: kind, reason: trimmed }, replay.current.key));
    } catch (err) {
      // Đã có hồ sơ khác đang mở thì giữ link mở hồ sơ đó tại chỗ.
      if (err.payload?.existingAdjustmentId) setError(err);
      else showToast({ type: 'error', title: 'Không lập được hồ sơ', message: err.message });
    } finally {
      setSaving(false);
    }
  }

  const handleClose = () => {
    if (!saving) onClose();
  };

  return (
    <Modal
      isOpen={isOpen}
      onClose={handleClose}
      title={`Lập hồ sơ điều chỉnh / hủy bảng ${sheet.code}`}
      subtitle="Bảng thanh toán gốc giữ nguyên và chỉ hết hiệu lực khi hồ sơ này ký hoàn tất."
      maxWidth="max-w-5xl"
      footer={
        <>
          <Button variant="secondary" disabled={saving} onClick={handleClose}>
            Hủy bỏ
          </Button>
          <Button icon={Save} disabled={saving || !preview} onClick={handleSave}>
            {saving ? 'Đang lưu…' : 'Lưu nháp'}
          </Button>
        </>
      }
    >
      <div className="space-y-4 text-sm text-slate-700">
        <fieldset className="grid gap-3 sm:grid-cols-2" disabled={saving}>
          <legend className="mb-1.5 text-sm font-medium">Loại hồ sơ</legend>
          {Object.entries(ADJUSTMENT_KIND_LABELS).map(([value, label]) => (
            <label key={value} className="flex cursor-pointer items-start gap-2.5 rounded-lg border border-slate-200 p-3">
              <input
                type="radio"
                name="adjustmentKind"
                value={value}
                checked={kind === value}
                onChange={() => setKind(value)}
                className="mt-1 accent-teal-700"
              />
              <span>
                <span className="block font-semibold text-slate-900">{label}</span>
                <span className="text-xs text-slate-600">{KIND_HINTS[value]}</span>
              </span>
            </label>
          ))}
        </fieldset>

        {error && (
          <div role="alert">
            <AlertBanner type="error" title="Không lập được hồ sơ" message={error.message}>
              {error.payload?.existingAdjustmentId && (
                <Link className="mt-1 inline-block text-sm font-semibold underline" to={`/bang-thanh-toan/${error.payload.existingAdjustmentId}`} onClick={onClose}>
                  Mở hồ sơ {error.payload.existingAdjustmentCode}
                </Link>
              )}
            </AlertBanner>
          </div>
        )}
        {!preview && !error && <p className="text-slate-500">Đang tính bản xem trước…</p>}
        {preview && renderPreview(preview)}

        <TextareaField
          label="Lý do"
          name="adjustmentReason"
          required
          maxLength={1000}
          value={reason}
          error={reasonError}
          disabled={saving}
          placeholder="Nêu rõ sai sót ở bảng gốc và căn cứ điều chỉnh / hủy"
          onChange={(e) => {
            setReason(e.target.value);
            setReasonError('');
          }}
        />
      </div>
    </Modal>
  );
}
