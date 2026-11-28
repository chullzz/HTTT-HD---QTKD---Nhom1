import React, { useState, useEffect } from 'react';
import { AlertTriangle, AlertCircle, FileEdit, Ban } from 'lucide-react';
import Modal from '../ui/Modal';
import Button from '../ui/Button';

export default function ReasonModal({
  isOpen,
  onClose,
  onConfirm,
  actionType = 'revision', // 'revision' | 'reject'
  contractCode = '',
  isSubmitting = false,
  documentType = ''
}) {
  const resubmittable = documentType === 'PriceList';
  const [reason, setReason] = useState('');
  const [touched, setTouched] = useState(false);

  useEffect(() => {
    if (isOpen) {
      setReason('');
      setTouched(false);
    }
  }, [isOpen]);

  const isRevision = actionType === 'revision';
  // APR-03: chỉ cần không rỗng, khớp kiểm tra ở backend.
  const isValid = reason.trim().length > 0;

  const handleConfirm = () => {
    setTouched(true);
    if (!isValid) return;
    onConfirm(reason.trim());
    onClose();
  };

  const quickTemplates = isRevision ? [
    'Thiếu điều khoản phạt vi phạm hợp đồng và bồi thường thiệt hại.',
    'Chưa đính kèm bản scan Giấy phép đăng ký kinh doanh có chứng thực.',
    'Thời hạn hiệu lực chưa thống nhất với phụ lục đơn giá tuyến biển.'
  ] : [
    'Khách hàng đang có tranh chấp công nợ quá hạn chưa giải quyết.',
    'Giá trị hợp đồng vượt hạn mức rủi ro quy định của công ty.',
    'Điều khoản thanh toán bất khả thi và không đảm bảo an toàn tài chính.'
  ];

  return (
    <Modal
      isOpen={isOpen}
      onClose={onClose}
      title={resubmittable
        ? (isRevision ? 'Yêu cầu sửa bảng giá' : 'Từ chối bảng giá')
        : (isRevision ? 'Yêu cầu sửa đổi hồ sơ hợp đồng' : 'Từ chối phê duyệt hồ sơ hợp đồng')}
      subtitle={`Áp dụng cho hồ sơ: ${contractCode}`}
      maxWidth="max-w-lg"
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Hủy bỏ
          </Button>
          <Button
            variant={isRevision ? 'primary' : 'destructive'}
            onClick={handleConfirm}
            disabled={!isValid || isSubmitting}
            className="flex items-center gap-2"
          >
            {isRevision ? <FileEdit className="w-4 h-4" /> : <Ban className="w-4 h-4" />}
            {isRevision ? 'Xác nhận yêu cầu sửa' : 'Xác nhận từ chối hồ sơ'}
          </Button>
        </>
      }
    >
      <div className="space-y-4">
        {/* Banner cảnh báo quy chế */}
        <div className={`p-3 rounded-md text-xs leading-relaxed flex items-start gap-2.5 ${
          isRevision 
            ? 'bg-[#FFFBEB] text-[#92400E] border border-[#FDE68A]' 
            : 'bg-[#FFF1F2] text-[#9F1239] border border-[#FECDD3]'
        }`}>
          {isRevision ? (
            <AlertCircle className="w-4 h-4 text-[#D97706] shrink-0 mt-0.5" />
          ) : (
            <AlertTriangle className="w-4 h-4 text-[#E11D48] shrink-0 mt-0.5" />
          )}
          <div>
            <p className="font-semibold mb-0.5">
              {resubmittable
                ? (isRevision ? 'Quy chế Yêu cầu sửa đổi' : 'Quy chế Từ chối bảng giá')
                : (isRevision ? 'Quy chế Yêu cầu sửa đổi (APR-03 & ADR 0004)' : 'Quy chế Từ chối hồ sơ (ADR 0004)')}
            </p>
            <p>
              {isRevision
                ? 'Hồ sơ sẽ được trả về cho Người phụ trách (Nhân viên Kinh doanh) để chỉnh sửa. Sau khi sửa và gửi lại, Lượt duyệt sẽ phải chạy lại từ đầu.'
                : resubmittable
                  ? 'Bảng giá chuyển Từ chối. Người phụ trách có thể sửa và gửi duyệt lại; Lượt duyệt mới chạy từ bước đầu.'
                  : 'Hành động Từ chối sẽ kết thúc Lượt duyệt và kết thúc hồ sơ ở trạng thái Từ chối vĩnh viễn, không thể gửi duyệt lại.'}
            </p>
          </div>
        </div>

        {/* Ô nhập lý do bắt buộc */}
        <div className="space-y-1.5">
          <label className="block text-xs font-semibold text-[#0F172A]">
            Lý do giải trình cụ thể <span className="text-[#BE123C]">*</span>
          </label>
          <textarea
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            onBlur={() => setTouched(true)}
            rows={4}
            maxLength={1000}
            placeholder={isRevision ? 'Nhập chi tiết các nội dung hoặc điều khoản cần chỉnh sửa...' : 'Nhập căn cứ từ chối phê duyệt hồ sơ...'}
            className={`w-full text-xs p-3 rounded-md border bg-white focus:outline-none focus:ring-2 transition-colors ${
              touched && !isValid 
                ? 'border-[#BE123C] focus:ring-[#BE123C]/20 text-[#0F172A]' 
                : 'border-[#CBD5E1] focus:ring-[#0F766E]/20 focus:border-[#0F766E]'
            }`}
          />
          {touched && !isValid && (
            <p className="text-xs text-[#BE123C] font-medium">Vui lòng nhập lý do</p>
          )}
        </div>

        {/* Gợi ý lý do mẫu */}
        <div>
          <p className="text-xs font-medium text-[#64748B] mb-1.5">
            Gợi ý nhanh (nhấp để chọn):
          </p>
          <div className="flex flex-col gap-1.5">
            {quickTemplates.map((text, idx) => (
              <button
                key={idx}
                type="button"
                onClick={() => setReason(text)}
                className="text-left text-xs p-2 rounded border border-[#E2E8F0] hover:bg-[#F8FAFC] hover:border-[#CBD5E1] text-[#334155] transition-colors"
              >
                • {text}
              </button>
            ))}
          </div>
        </div>
      </div>
    </Modal>
  );
}
