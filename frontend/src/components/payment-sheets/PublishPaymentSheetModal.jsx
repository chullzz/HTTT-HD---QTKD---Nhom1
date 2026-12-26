import React, { useEffect, useState } from 'react';
import { Link } from 'react-router';
import { FileCheck2 } from 'lucide-react';
import AlertBanner from '../ui/AlertBanner';
import Button from '../ui/Button';
import DateField, { dmyToIso, isoToDmy } from '../ui/DateField';
import Modal from '../ui/Modal';
import { publishPaymentSheet } from '../../services/paymentSheetApi';
import { DEFAULT_DUE_DAYS, vietnamDay } from '../../services/receivables';

function findDueDateError(text) {
  if (!text.trim()) return 'Vui lòng nhập hạn thanh toán.';
  const iso = dmyToIso(text);
  if (!iso) return 'Hạn thanh toán không đúng định dạng DD/MM/YYYY.';
  return iso < vietnamDay() ? 'Hạn thanh toán không được trước ngày phát hành.' : '';
}

/** UC-42: xác nhận hạn thanh toán rồi phát hành bảng đã Ký hoàn tất; backend tạo Công nợ trong cùng giao dịch. */
export default function PublishPaymentSheetModal({ sheet, isOpen, onClose, onPublished, onFailed, formatCurrency }) {
  const [dueDate, setDueDate] = useState('');
  const [dueDateError, setDueDateError] = useState('');
  const [error, setError] = useState(null);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    if (!isOpen) return;
    setDueDate(isoToDmy(vietnamDay(Date.now(), DEFAULT_DUE_DAYS)));
    setDueDateError('');
    setError(null);
  }, [isOpen]);

  // Mất kết nối lúc lưu: trang tải lại có thể thấy bảng đã phát hành dù yêu cầu báo lỗi.
  const alreadyPublished = Boolean(error) && (error.payload?.currentStatus === 'Published' || sheet.status === 'Published');
  const existingReceivable = error?.payload?.receivable ?? sheet.receivable;

  const handleClose = () => {
    if (!saving) onClose();
  };

  async function handlePublish() {
    const invalid = findDueDateError(dueDate);
    setDueDateError(invalid);
    if (invalid) return;

    setSaving(true);
    setError(null);
    try {
      onPublished(await publishPaymentSheet(sheet.id, dmyToIso(dueDate)));
    } catch (err) {
      const serverDueDateError = err.payload?.errors?.dueDate?.[0];
      if (serverDueDateError) {
        setDueDateError(serverDueDateError);
      } else {
        setError(err);
        onFailed();
      }
    } finally {
      setSaving(false);
    }
  }

  return (
    <Modal
      isOpen={isOpen}
      onClose={handleClose}
      title={`Phát hành bảng thanh toán ${sheet.code}`}
      subtitle="Lưu bản PDF đã ký và tạo khoản Công nợ để theo dõi thu tiền."
      footer={
        <>
          <Button variant="secondary" disabled={saving} onClick={handleClose}>
            {alreadyPublished ? 'Đóng' : 'Hủy bỏ'}
          </Button>
          {!alreadyPublished && (
            <Button icon={FileCheck2} disabled={saving} onClick={handlePublish}>
              {saving ? 'Đang phát hành…' : 'Xác nhận phát hành'}
            </Button>
          )}
        </>
      }
    >
      <div className="space-y-4 text-sm text-slate-700">
        {error && (
          <div role="alert">
            <AlertBanner
              type={alreadyPublished ? 'warning' : 'error'}
              title={alreadyPublished ? 'Bảng này đã phát hành' : 'Chưa phát hành được'}
              message={error.message}
            >
              {error.payload?.openAdjustmentId && (
                <Link className="mt-1 inline-block text-sm font-semibold underline" to={`/bang-thanh-toan/${error.payload.openAdjustmentId}`} onClick={onClose}>
                  Mở hồ sơ {error.payload.openAdjustmentCode}
                </Link>
              )}
              {alreadyPublished && existingReceivable && (
                <Link className="mt-1 inline-block text-sm font-semibold underline" to={`/cong-no/${existingReceivable.id}`} onClick={onClose}>
                  Xem khoản Công nợ đã có
                </Link>
              )}
            </AlertBanner>
          </div>
        )}
        <dl className="space-y-3">
          <div>
            <dt className="text-slate-600">Khách hàng</dt>
            <dd className="font-medium text-slate-900">{sheet.customerName}</dd>
          </div>
          <div>
            <dt className="text-slate-600">Số phải thu</dt>
            <dd className="font-mono text-lg font-bold text-teal-800">{formatCurrency(sheet.grandTotal)}</dd>
          </div>
          <div>
            <dt className="text-slate-600">Điều khoản thanh toán của Hợp đồng {sheet.contractCode}</dt>
            <dd className="whitespace-pre-wrap break-words font-medium text-slate-900">
              {sheet.paymentTerms?.trim() || 'Hợp đồng chưa ghi điều khoản thanh toán.'}
            </dd>
          </div>
        </dl>
        {!alreadyPublished && (
          <DateField
            label="Hạn thanh toán"
            name="dueDate"
            required
            value={dueDate}
            min={vietnamDay()}
            error={dueDateError}
            helperText={`Điền sẵn ${DEFAULT_DUE_DAYS} ngày kể từ hôm nay. Đối chiếu với điều khoản của Hợp đồng trước khi xác nhận.`}
            disabled={saving}
            onChange={(value) => {
              setDueDate(value);
              setDueDateError('');
            }}
          />
        )}
      </div>
    </Modal>
  );
}
