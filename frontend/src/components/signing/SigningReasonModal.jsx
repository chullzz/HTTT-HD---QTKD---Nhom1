import React, { useEffect, useState } from 'react';
import { AlertCircle, AlertTriangle, Ban, Send } from 'lucide-react';
import Button from '../ui/Button';
import Modal from '../ui/Modal';
import { validateSigningReason } from '../../services/signingHelpers';
import { getSigningReasonModalConfig } from './signingModalConfig';

/**
 * Modal nhập lý do bắt buộc cho:
 * - Từ chối ký (Ban Giám đốc / Khách hàng)
 * - Đề nghị gửi lại phiên ký (Khách hàng)
 */
export default function SigningReasonModal({
  isOpen,
  onClose,
  onConfirm,
  actionType = 'decline', // 'decline' | 'request_resend'
  actorMode = 'director', // 'director' | 'customer'
  documentType = 'Contract',
  documentCode = '',
  isSubmitting = false,
  submitError = null,
}) {
  const [reason, setReason] = useState('');
  const [touched, setTouched] = useState(false);

  useEffect(() => {
    if (isOpen) {
      setReason('');
      setTouched(false);
    }
  }, [isOpen, actionType]);

  const config = getSigningReasonModalConfig({
    actionType,
    actorMode,
    documentType,
    documentCode,
  });

  const validation = validateSigningReason(reason);

  const handleConfirm = async () => {
    setTouched(true);
    if (!validation.valid || isSubmitting) return;
    await onConfirm(validation.trimmed);
  };

  const isErrorTone = config.bannerTone === 'error';

  return (
    <Modal
      isOpen={isOpen}
      onClose={isSubmitting ? () => {} : onClose}
      title={config.title}
      subtitle={config.subtitle}
      maxWidth="max-w-lg"
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={isSubmitting}>
            Hủy bỏ
          </Button>
          <Button
            variant={config.confirmVariant}
            onClick={handleConfirm}
            disabled={!validation.valid || isSubmitting}
            icon={actionType === 'request_resend' ? Send : Ban}
          >
            {isSubmitting ? 'Đang gửi…' : config.confirmLabel}
          </Button>
        </>
      }
    >
      <div className="space-y-4">
        <div
          className={`p-3 rounded-md text-xs leading-relaxed flex items-start gap-2.5 border ${
            isErrorTone
              ? 'bg-[#FFF1F2] text-[#9F1239] border-[#FECDD3]'
              : 'bg-[#FFFBEB] text-[#92400E] border-[#FDE68A]'
          }`}
        >
          {isErrorTone ? (
            <AlertTriangle size={16} className="text-[#E11D48] shrink-0 mt-0.5" />
          ) : (
            <AlertCircle size={16} className="text-[#D97706] shrink-0 mt-0.5" />
          )}
          <div>
            <p className="font-semibold mb-0.5">{config.bannerTitle}</p>
            <p>{config.bannerMessage}</p>
          </div>
        </div>

        <div className="space-y-1.5">
          <div className="flex items-center justify-between">
            <label htmlFor="signing-reason-input" className="block text-xs font-semibold text-[#0F172A]">
              Lý do cụ thể <span className="text-[#BE123C]">*</span>
            </label>
            <span className="text-xs text-[#64748B] tabular-nums">{reason.length}/1000</span>
          </div>
          <textarea
            id="signing-reason-input"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            onBlur={() => setTouched(true)}
            disabled={isSubmitting}
            rows={4}
            maxLength={1000}
            placeholder={config.placeholder}
            className={`w-full text-sm p-3 rounded border bg-white focus:outline-none transition-colors ${
              touched && !validation.valid
                ? 'border-[#BE123C] focus:ring-2 focus:ring-[#BE123C]/20 text-[#0F172A]'
                : 'border-[#CBD5E1] focus:border-[#0284C7] focus:ring-[3px] focus:ring-[#0284C7]/15 text-[#0F172A]'
            }`}
          />
          {touched && validation.error && (
            <p className="text-xs text-[#BE123C] font-medium">{validation.error}</p>
          )}
          {submitError && (
            <div
              role="alert"
              className="p-2.5 rounded border border-[#FECDD3] bg-[#FFF1F2] text-xs text-[#9F1239] flex items-start gap-2"
            >
              <AlertTriangle size={14} className="text-[#E11D48] shrink-0 mt-0.5" />
              <span>{submitError}</span>
            </div>
          )}
        </div>

        <div>
          <p className="text-xs font-medium text-[#475569] mb-1.5">Gợi ý nhanh (nhấp để chọn):</p>
          <div className="flex flex-col gap-1.5">
            {config.quickTemplates.map((template) => (
              <button
                key={template}
                type="button"
                disabled={isSubmitting}
                onClick={() => {
                  setReason(template);
                  setTouched(true);
                }}
                className="text-left text-xs p-2 rounded border border-[#E2E8F0] hover:bg-[#F8FAFC] hover:border-[#CBD5E1] text-[#1E293B] transition-colors disabled:opacity-50"
              >
                • {template}
              </button>
            ))}
          </div>
        </div>
      </div>
    </Modal>
  );
}
