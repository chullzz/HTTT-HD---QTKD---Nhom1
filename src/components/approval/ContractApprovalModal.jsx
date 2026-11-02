import React, { useState } from 'react';
import { AlertCircle, CheckCircle2, X } from 'lucide-react';
import Button from '../ui/Button';

export default function ContractApprovalModal({
  contract,
  checks,
  onClose,
  onConfirm,
  isSubmitting,
  error
}) {
  const [note, setNote] = useState('');
  const canSubmit = checks.every((check) => check.valid) && !isSubmitting;

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-[#0F172A]/50 p-4">
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="submit-approval-title"
        className="w-full max-w-xl rounded-xl bg-white shadow-2xl"
      >
        <div className="flex items-start justify-between border-b border-[#E2E8F0] px-6 py-5">
          <div>
            <h2 id="submit-approval-title" className="font-heading text-lg font-bold text-[#0F172A]">
              Gửi hồ sơ trình duyệt
            </h2>
            <p className="mt-1 text-sm text-[#475569]">
              Kiểm tra tóm tắt trước khi chuyển {contract.id} sang quy trình phê duyệt.
            </p>
          </div>
          <button type="button" onClick={onClose} aria-label="Đóng" className="text-[#64748B] hover:text-[#0F172A]">
            <X size={20} />
          </button>
        </div>

        <div className="space-y-5 px-6 py-5">
          <div className="rounded-lg border border-[#E2E8F0] bg-[#F8FAFC] p-4">
            <div className="grid grid-cols-2 gap-4 text-sm">
              <div>
                <p className="text-xs text-[#64748B]">Hợp đồng</p>
                <p className="mt-1 font-semibold text-[#0F172A]">{contract.id}</p>
              </div>
              <div>
                <p className="text-xs text-[#64748B]">Khách hàng</p>
                <p className="mt-1 font-semibold text-[#0F172A]">{contract.customer?.name}</p>
              </div>
              <div>
                <p className="text-xs text-[#64748B]">Thời hạn</p>
                <p className="mt-1 font-medium text-[#0F172A]">{contract.startDate} - {contract.endDate}</p>
              </div>
              <div>
                <p className="text-xs text-[#64748B]">Bước duyệt</p>
                <p className="mt-1 font-medium text-[#0F172A]">Pháp chế → Ban Giám đốc</p>
              </div>
            </div>
          </div>

          <div>
            <p className="mb-2 text-sm font-semibold text-[#0F172A]">Điều kiện gửi duyệt</p>
            <div className="space-y-2">
              {checks.map((check) => (
                <div key={check.label} className={`flex items-center gap-2 text-sm ${check.valid ? 'text-[#15803D]' : 'text-[#BE123C]'}`}>
                  {check.valid ? <CheckCircle2 size={16} /> : <AlertCircle size={16} />}
                  <span>{check.label}</span>
                </div>
              ))}
            </div>
          </div>

          <div>
            <label htmlFor="approval-note" className="mb-1.5 block text-sm font-medium text-[#475569]">
              Ghi chú <span className="font-normal text-[#64748B]">(không bắt buộc)</span>
            </label>
            <textarea
              id="approval-note"
              value={note}
              onChange={(event) => setNote(event.target.value)}
              rows={3}
              placeholder="Nhập ghi chú cho người xử lý bước đầu..."
              className="w-full resize-none rounded border border-[#CBD5E1] px-3 py-2 text-sm outline-none focus:border-[#0284C7] focus:ring-1 focus:ring-[#0284C7]"
            />
          </div>

          {error && (
            <div role="alert" className="rounded border border-[#FECDD3] bg-[#FFF1F2] px-3 py-2 text-sm text-[#BE123C]">
              {error}
            </div>
          )}
        </div>

        <div className="flex justify-end gap-3 border-t border-[#E2E8F0] px-6 py-4">
          <Button variant="secondary" onClick={onClose} disabled={isSubmitting}>Hủy</Button>
          <Button onClick={() => onConfirm(note)} disabled={!canSubmit}>
            {isSubmitting ? 'Đang gửi...' : 'Xác nhận gửi duyệt'}
          </Button>
        </div>
      </div>
    </div>
  );
}
