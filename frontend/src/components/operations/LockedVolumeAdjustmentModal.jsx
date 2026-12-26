import React, { useCallback, useEffect, useState } from 'react';
import AlertBanner from '../ui/AlertBanner';
import Button from '../ui/Button';
import { isoToDmy } from '../ui/DateField';
import InputField from '../ui/InputField';
import Modal from '../ui/Modal';
import TextareaField from '../ui/TextareaField';
import { apiFetch } from '../../services/api';
import {
  MAX_ADJUSTMENT_REASON_LENGTH,
  buildAdjustmentRequest,
  describeAffectedSheet,
  toFieldErrors,
} from '../../services/lockedVolumeAdjustment';
import { formatQuantity } from '../../services/productionVolume';

/**
 * Điều chỉnh một dòng sản lượng của kỳ đã khóa (UC-46, TASK-87). `volumeId` null thì không hiện.
 * Kỳ đã dùng lập Bảng thanh toán: xem cảnh báo và chọn tiếp tục rồi mới nhập được.
 */
export default function LockedVolumeAdjustmentModal({ volumeId, onClose, onSaved }) {
  const [context, setContext] = useState(null);
  const [acknowledged, setAcknowledged] = useState(false);
  const [quantity, setQuantity] = useState('');
  const [reason, setReason] = useState('');
  const [errors, setErrors] = useState({});
  const [problem, setProblem] = useState(null);
  const [saving, setSaving] = useState(false);

  const load = useCallback(async (id, isCurrent = () => true) => {
    setContext(null);
    setAcknowledged(false);
    setErrors({});
    try {
      const data = await apiFetch(`/api/v1/production-volumes/${id}/adjustment-context`);
      if (isCurrent()) setContext(data);
    } catch (err) {
      if (isCurrent()) {
        setProblem(err.status === 403 ? 'Bạn không có quyền điều chỉnh sản lượng của kỳ đã khóa.' : err.payload?.detail ?? err.message);
      }
    }
  }, []);

  useEffect(() => {
    if (!volumeId) return undefined;
    let current = true;
    setQuantity('');
    setReason('');
    setProblem(null);
    load(volumeId, () => current);
    return () => { current = false; };
  }, [volumeId, load]);

  const close = useCallback(() => {
    if (!saving) onClose();
  }, [saving, onClose]);

  const sheets = context?.paymentSheets ?? [];
  const mustAcknowledge = sheets.length > 0 && !acknowledged;

  async function save() {
    const result = buildAdjustmentRequest({ quantity, reason, currentQuantity: context.quantity, acknowledged });
    setErrors(result.errors);
    if (!result.body || saving) return;

    setSaving(true);
    setProblem(null);
    try {
      const saved = await apiFetch(`/api/v1/production-volumes/${volumeId}/adjust-locked`, {
        method: 'PUT',
        body: JSON.stringify(result.body),
      });
      onSaved(saved, context);
    } catch (err) {
      const conflict = err.payload?.reason;
      if (conflict === 'VolumeChanged' || conflict === 'PaymentSheetsAffected') {
        // Dữ liệu vừa đổi: tải lại số hiện tại và cảnh báo mới, giữ nội dung người dùng đã nhập.
        setProblem(err.payload.detail);
        await load(volumeId);
      } else {
        const fieldErrors = toFieldErrors(err);
        setErrors(fieldErrors);
        if (Object.keys(fieldErrors).length === 0) setProblem(err.payload?.detail ?? err.message);
      }
    } finally {
      setSaving(false);
    }
  }

  return (
    <Modal
      isOpen={Boolean(volumeId)}
      onClose={close}
      title="Điều chỉnh sản lượng sau khóa kỳ"
      subtitle={context ? `${context.contractCode} · ${context.periodName}` : undefined}
      footer={mustAcknowledge ? (
        <>
          <Button variant="secondary" onClick={close}>Dừng</Button>
          <Button onClick={() => setAcknowledged(true)}>Tiếp tục điều chỉnh</Button>
        </>
      ) : (
        <>
          <Button variant="secondary" onClick={close} disabled={saving}>Hủy</Button>
          <Button onClick={save} disabled={!context || saving}>{saving ? 'Đang lưu...' : 'Lưu điều chỉnh'}</Button>
        </>
      )}
    >
      <div className="space-y-4">
        {problem && <AlertBanner type="error" title="Chưa thể điều chỉnh" message={problem} />}
        {!context && !problem && <p className="text-sm text-[#64748B]">Đang tải bản ghi sản lượng...</p>}

        {context && (
          <dl className="grid grid-cols-2 gap-x-4 gap-y-3 text-sm">
            <Info label="Dịch vụ" value={`${context.serviceCode} — ${context.serviceName}`} />
            <Info label="Số lượng hiện tại" value={`${formatQuantity(context.quantity)} ${context.unit}`} />
            <Info label="Ngày phát sinh" value={isoToDmy(context.occurrenceDate)} />
            <Info label="Số chứng từ" value={context.documentNumber || '—'} />
          </dl>
        )}

        {sheets.length > 0 && (
          <AlertBanner type="warning" title="Kỳ này đã được dùng để lập bảng thanh toán">
            <ul className="mt-2 space-y-2 text-sm">
              {sheets.map((sheet) => {
                const info = describeAffectedSheet(sheet);
                return (
                  <li key={sheet.id}>
                    <span className="font-semibold">{sheet.code}</span> ({info.status}). {info.action}
                  </li>
                );
              })}
            </ul>
          </AlertBanner>
        )}

        {context && !mustAcknowledge && (
          <>
            <InputField
              label={`Số lượng mới (${context.unit})`}
              required
              tabular
              value={quantity}
              onChange={(e) => setQuantity(e.target.value)}
              error={errors.newQuantity}
              helperText="Phần thập phân dùng dấu phẩy, ví dụ 12,5."
              disabled={saving}
            />
            <TextareaField
              label="Lý do điều chỉnh"
              required
              rows={3}
              maxLength={MAX_ADJUSTMENT_REASON_LENGTH}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              error={errors.reason}
              disabled={saving}
            />
            <p className="text-sm text-[#475569]">
              Sau khi lưu, kỳ vẫn khóa và chuyển sang Chờ đối soát lại. Kế toán và nhân viên Khai thác sẽ nhận thông báo.
            </p>
          </>
        )}
      </div>
    </Modal>
  );
}

function Info({ label, value }) {
  return (
    <div>
      <dt className="text-xs text-[#64748B]">{label}</dt>
      <dd className="mt-0.5 font-medium text-[#0F172A] tabular-nums">{value}</dd>
    </div>
  );
}
