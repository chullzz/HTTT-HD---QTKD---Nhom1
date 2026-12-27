import { formatMoney } from '../../services/priceFormatting';
import { isoToDmy } from '../ui/DateField';
import React, { useState } from 'react';
import { SendHorizontal, ShieldCheck, CheckCircle2, AlertCircle } from 'lucide-react';
import Modal from '../ui/Modal';
import Button from '../ui/Button';
import AlertBanner from '../ui/AlertBanner';
import { validateAddendumDraft, validateContractDraft } from '../../services/contractDraft';
import { ADDENDUM_CHANGE_TYPE_LABELS } from '../../data/contractStatus';

export default function SubmitApprovalModal({
  isOpen,
  onClose,
  onConfirm,
  contract,
  submitError
}) {
  const [isSubmitting, setIsSubmitting] = useState(false);

  if (!contract) return null;

  const isAddendum = Boolean(contract.isAddendum);
  const subject = isAddendum ? 'phụ lục' : 'hợp đồng';
  // Kiểm tra tính đầy đủ thông tin bắt buộc bằng validator dùng chung (PB-03 & Standards #3; Phụ lục: TASK-58.1)
  const { isValid, errors } = isAddendum ? validateAddendumDraft(contract) : validateContractDraft(contract);
  const isNameValid = !errors.name;
  const isCustomerValid = !errors.customer;
  const isValueValid = !errors.value;
  const isDatesValid = !errors.dates;
  const isAttachmentsValid = !errors.files;
  const apiErrorDetails = Object.values(submitError?.errors || {});
  const apiErrorMessage = apiErrorDetails.length > 0
    ? apiErrorDetails.join(' ')
    : submitError?.message;

  const handleConfirm = async () => {
    if (!isValid) return;
    setIsSubmitting(true);
    try {
      await onConfirm();
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <Modal
      isOpen={isOpen}
      onClose={isSubmitting ? () => {} : onClose}
      title={`Gửi duyệt ${subject}`}
      subtitle="Xác nhận chuyển hồ sơ vào quy trình phê duyệt nội bộ"
      maxWidth="max-w-xl"
      footer={
        <>
          <Button
            variant="secondary"
            onClick={onClose}
            disabled={isSubmitting}
          >
            Hủy bỏ
          </Button>
          <Button
            variant="primary"
            onClick={handleConfirm}
            disabled={isSubmitting || !isValid}
            className="flex items-center gap-2"
          >
            <SendHorizontal className="w-4 h-4" />
            {isSubmitting ? 'Đang gửi...' : 'Xác nhận gửi duyệt'}
          </Button>
        </>
      }
    >
      <div className="space-y-4">
        {submitError && (
          <AlertBanner
            type="error"
            title={`Không thể gửi duyệt ${subject}`}
            message={apiErrorMessage}
          />
        )}

        {/* Cảnh báo nếu hồ sơ thiếu thông tin bắt buộc */}
        {!isValid && (
          <AlertBanner
            type="error"
            title="Hồ sơ thiếu thông tin bắt buộc"
            message={isAddendum
              ? Object.values(errors).join(' ')
              : 'Không thể gửi duyệt hợp đồng khi còn thiếu hoặc chưa hợp lệ: Tên hợp đồng, Khách hàng, Giá trị, Thời hạn hiệu lực, Điều khoản hợp đồng hoặc Tệp đính kèm.'}
          />
        )}

        {/* Tóm tắt thông tin Phụ lục (TASK-58.1) */}
        {isAddendum && (
          <div className="rounded-md border border-[#E2E8F0] bg-[#F8FAFC] p-4 text-xs space-y-2.5">
            <div className="flex items-center justify-between pb-2 border-b border-[#E2E8F0]">
              <span className="text-[#64748B] font-medium">Mã phụ lục:</span>
              <span className="font-bold text-[#0F172A] font-mono">{contract.code}</span>
            </div>
            <div className="flex items-center justify-between">
              <span className="text-[#64748B]">Hợp đồng gốc:</span>
              <span className="font-semibold text-[#0F172A] font-mono">{contract.parentContract?.code}</span>
            </div>
            <div className="flex items-center justify-between">
              <span className="text-[#64748B]">Khách hàng:</span>
              <span className={`font-medium text-right max-w-[280px] ${errors.customer ? 'text-[#BE123C]' : 'text-[#0F172A]'}`}>
                {errors.customer || contract.customer?.name}
              </span>
            </div>
            <div className="flex items-center justify-between">
              <span className="text-[#64748B]">Loại thay đổi:</span>
              <span className={`font-medium text-right max-w-[280px] ${errors.changeTypes ? 'text-[#BE123C]' : 'text-[#0F172A]'}`}>
                {errors.changeTypes || (contract.changeTypes ?? []).map((type) => ADDENDUM_CHANGE_TYPE_LABELS[type] ?? type).join(', ')}
              </span>
            </div>
            <div className="flex items-center justify-between">
              <span className="text-[#64748B]">Ngày hiệu lực:</span>
              <span className={`font-medium tabular-nums ${errors.effectiveDate ? 'text-[#BE123C]' : 'text-[#0F172A]'}`}>
                {errors.effectiveDate || isoToDmy(contract.startDate)}
              </span>
            </div>
            {contract.changeTypes?.includes('Term') && (
              <div className="flex items-center justify-between">
                <span className="text-[#64748B]">Ngày kết thúc mới:</span>
                <span className={`font-medium tabular-nums ${errors.newEndDate ? 'text-[#BE123C]' : 'text-[#0F172A]'}`}>
                  {errors.newEndDate || isoToDmy(contract.endDate)}
                </span>
              </div>
            )}
            {contract.changeTypes?.includes('PaymentTerms') && (
              <div className="flex items-start justify-between gap-4">
                <span className="text-[#64748B] whitespace-nowrap">Điều khoản thanh toán mới:</span>
                <span className={`font-medium text-right max-w-[280px] ${errors.newPaymentTerms ? 'text-[#BE123C]' : 'text-[#0F172A]'}`}>
                  {errors.newPaymentTerms || contract.paymentTerms}
                </span>
              </div>
            )}
            <div className="flex items-center justify-between">
              <span className="text-[#64748B]">Tệp đính kèm:</span>
              <span className={`font-medium text-right max-w-[280px] ${errors.files ? 'text-[#BE123C]' : 'text-[#0F172A]'}`}>
                {errors.files || `${contract.attachments?.length || 0} tệp`}
              </span>
            </div>
          </div>
        )}

        {/* Tóm tắt thông tin hồ sơ */}
        {!isAddendum && (
        <div className="rounded-md border border-[#E2E8F0] bg-[#F8FAFC] p-4 text-xs space-y-2.5">
          <div className="flex items-center justify-between pb-2 border-b border-[#E2E8F0]">
            <span className="text-[#64748B] font-medium">Mã hợp đồng:</span>
            <span className="font-bold text-[#0F172A] font-mono">{contract.code || 'Chưa có mã'}</span>
          </div>
          <div className="flex items-center justify-between">
            <span className="text-[#64748B]">Tên hợp đồng:</span>
            <span className={`font-semibold text-right truncate max-w-[280px] ${!isNameValid ? 'text-[#BE123C]' : 'text-[#0F172A]'}`}>
              {contract.name || '(Thiếu tên hợp đồng)'}
            </span>
          </div>
          <div className="flex items-center justify-between">
            <span className="text-[#64748B]">Khách hàng:</span>
            <span className={`font-medium text-right max-w-[280px] ${!isCustomerValid ? 'text-[#BE123C]' : 'text-[#0F172A]'}`}>
              {errors.customer || (contract.customer?.name ? `${contract.customer.name} (${contract.customer.taxCode || contract.customer.id})` : '(Chưa chọn khách hàng)')}
            </span>
          </div>
          <div className="flex items-center justify-between">
            <span className="text-[#64748B]">Giá trị hợp đồng:</span>
            <span className={`font-bold tabular-nums text-sm ${!isValueValid ? 'text-[#BE123C]' : 'text-[#0F766E]'}`}>
              {contract.value ? formatMoney(contract.value, contract.currency || 'VND') : '(Chưa nhập giá trị)'}
            </span>
          </div>
          <div className="flex items-center justify-between">
            <span className="text-[#64748B]">Thời hạn hiệu lực:</span>
            <span className={`font-medium tabular-nums ${!isDatesValid ? 'text-[#BE123C]' : 'text-[#0F172A]'}`}>
              {contract.startDate && contract.endDate ? `${isoToDmy(contract.startDate)} → ${isoToDmy(contract.endDate)}` : '(Chưa nhập đủ thời hạn)'}
            </span>
          </div>
          <div className="flex items-center justify-between">
            <span className="text-[#64748B]">Tệp đính kèm:</span>
            <span className={`font-medium text-right max-w-[280px] ${!isAttachmentsValid ? 'text-[#BE123C]' : 'text-[#0F172A]'}`}>
              {errors.files || `${contract.attachments?.length || 0} tệp`}
            </span>
          </div>
        </div>
        )}

        {/* Lộ trình duyệt mẫu (Quy trình 2 bước Sprint 1) */}
        <div>
          <h4 className="text-xs font-semibold text-[#475569] tracking-wide mb-2">
            Lộ trình phê duyệt mẫu (Sprint 1)
          </h4>
          <div className="rounded-md border border-[#E2E8F0] divide-y divide-[#E2E8F0]">
            <div className="p-3 flex items-start gap-3 bg-white">
              <div className="w-6 h-6 rounded-full bg-[#E0F2FE] text-[#0284C7] flex items-center justify-center font-bold text-xs shrink-0 mt-0.5">
                1
              </div>
              <div className="min-w-0 flex-1">
                <div className="flex items-center justify-between">
                  <p className="text-xs font-semibold text-[#0F172A]">Phòng Pháp chế</p>
                  <span className="text-xs text-[#0284C7] bg-[#E0F2FE] px-2 py-0.5 rounded font-medium">Bước tiếp theo</span>
                </div>
                <p className="text-xs text-[#64748B] mt-0.5">
                  Nhân viên Pháp chế kiểm tra tính pháp lý, điều khoản dịch vụ và thanh toán.
                </p>
              </div>
            </div>

            <div className="p-3 flex items-start gap-3 bg-white">
              <div className="w-6 h-6 rounded-full bg-[#F1F5F9] text-[#64748B] flex items-center justify-center font-bold text-xs shrink-0 mt-0.5">
                2
              </div>
              <div className="min-w-0 flex-1">
                <p className="text-xs font-semibold text-[#0F172A]">Ban Giám đốc</p>
                <p className="text-xs text-[#64748B] mt-0.5">
                  Giám đốc xem xét kết quả thẩm định và ra quyết định phê duyệt ban hành.
                </p>
              </div>
            </div>
          </div>
        </div>

        {/* Cảnh báo quy tắc */}
        {isValid && (
          <AlertBanner
            type="info"
            title="Lưu ý khi gửi duyệt"
            message="Sau khi gửi, hồ sơ sẽ chuyển sang trạng thái 'Chờ duyệt' (PendingApproval) và khóa quyền chỉnh sửa để phục vụ công tác thẩm định."
          />
        )}
      </div>
    </Modal>
  );
}
