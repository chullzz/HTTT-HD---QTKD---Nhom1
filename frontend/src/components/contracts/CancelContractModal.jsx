import React, { useEffect, useState } from 'react';
import { AlertTriangle, Ban, X } from 'lucide-react';
import Button from '../ui/Button';
import TextareaField from '../ui/TextareaField';
import AlertBanner from '../ui/AlertBanner';

// Hộp thoại xác nhận hủy Hợp đồng hoặc Phụ lục (PB-21, PB-28, UC-19, UC-26 A1).
// Bắt buộc nhập lý do trước khi xác nhận; hiển thị cảnh báo hồ sơ liên quan với Hợp đồng.
export default function CancelContractModal({
  isOpen,
  onClose,
  onConfirm,
  contract,
  submitting,
  serverError
}) {
  const [reason, setReason] = useState('');
  const [reasonError, setReasonError] = useState(null);

  useEffect(() => {
    if (isOpen) {
      setReason('');
      setReasonError(null);
    }
  }, [isOpen]);

  if (!isOpen || !contract) return null;

  const isAddendum = Boolean(contract.isAddendum);
  const subject = isAddendum ? 'phụ lục' : 'hợp đồng';
  const warnings = contract.relatedWarnings;
  const warningParts = [];
  if (!isAddendum && warnings) {
    if (warnings.pendingAddendaCount > 0) {
      warningParts.push(`${warnings.pendingAddendaCount} phụ lục chưa kết thúc`);
    }
    if (warnings.activePriceListsCount > 0) {
      warningParts.push(`${warnings.activePriceListsCount} bảng giá đã duyệt hoặc đang áp dụng`);
    }
  }

  const handleSubmit = (event) => {
    event.preventDefault();
    const trimmed = reason.trim();
    if (!trimmed) {
      setReasonError('Vui lòng nhập lý do hủy.');
      return;
    }
    if (trimmed.length > 1000) {
      setReasonError('Lý do hủy tối đa 1000 ký tự.');
      return;
    }
    setReasonError(null);
    onConfirm(trimmed);
  };

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/50 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="cancel-contract-modal-title"
    >
      <div className="w-full max-w-lg rounded-lg bg-white border border-[#E2E8F0] shadow-xl overflow-hidden">
        <div className="flex items-center justify-between px-5 py-4 border-b border-[#E2E8F0]">
          <div className="flex items-center gap-2.5">
            <div className="w-8 h-8 rounded-full bg-[#FFF1F2] text-[#BE123C] flex items-center justify-center shrink-0">
              <Ban size={16} />
            </div>
            <h2 id="cancel-contract-modal-title" className="text-base font-heading font-semibold text-[#0F172A]">
              Hủy {subject} {contract.code}
            </h2>
          </div>
          <button
            type="button"
            onClick={onClose}
            disabled={submitting}
            aria-label="Đóng hộp thoại"
            className="p-1 rounded text-[#64748B] hover:bg-[#F1F5F9] hover:text-[#0F172A]"
          >
            <X size={18} />
          </button>
        </div>

        <form onSubmit={handleSubmit} className="p-5 space-y-4" noValidate>
          <p className="text-sm text-[#475569] leading-relaxed">
            {isAddendum
              ? 'Phụ lục sẽ chuyển sang trạng thái Đã hủy và được lưu vết trong nhật ký hệ thống. Hợp đồng gốc giữ nguyên trạng thái và hiệu lực.'
              : 'Hợp đồng sẽ chuyển sang trạng thái Đã hủy, không bị xóa khỏi hệ thống và không thể khôi phục sau khi hủy.'}
          </p>

          {warningParts.length > 0 && (
            <div className="rounded-lg border border-[#FDE68A] bg-[#FFFBEB] p-3.5 text-sm text-[#92400E] flex items-start gap-2.5">
              <AlertTriangle size={16} className="mt-0.5 shrink-0 text-[#D97706]" />
              <div>
                <p className="font-semibold">Hợp đồng còn hồ sơ liên quan</p>
                <p className="mt-0.5 text-xs leading-relaxed">
                  Hiện có {warningParts.join(' và ')} đang gắn với hợp đồng này. Hủy hợp đồng không tự động hủy các phụ lục liên quan.
                </p>
              </div>
            </div>
          )}

          {serverError && (
            <AlertBanner type="error" title="Chưa thể hủy hồ sơ" message={serverError} />
          )}

          <TextareaField
            label="Lý do hủy"
            required
            rows={3}
            value={reason}
            onChange={(e) => {
              setReason(e.target.value);
              if (reasonError) setReasonError(null);
            }}
            placeholder={`Nhập lý do hủy ${subject}...`}
            error={reasonError}
          />

          <div className="flex items-center justify-end gap-3 pt-2 border-t border-[#F1F5F9]">
            <Button variant="secondary" onClick={onClose} disabled={submitting}>
              Đóng
            </Button>
            <Button type="submit" variant="destructive" icon={Ban} disabled={submitting}>
              {submitting ? 'Đang xử lý...' : `Xác nhận hủy ${subject}`}
            </Button>
          </div>
        </form>
      </div>
    </div>
  );
}
