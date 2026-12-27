import React, { useEffect, useState } from 'react';
import { CheckCircle2, Send } from 'lucide-react';
import AlertBanner from '../ui/AlertBanner';
import Button from '../ui/Button';
import Modal from '../ui/Modal';
import {
  reconcilePaymentSheetManual,
  sendPaymentSheetReconciliation,
} from '../../services/paymentSheetApi';

export default function ReconcilePaymentSheetModal({ sheet, mode, isOpen, onClose, onCompleted }) {
  const [format, setFormat] = useState('pdf');
  const [outcome, setOutcome] = useState('Agreed');
  const [note, setNote] = useState('');
  const [files, setFiles] = useState([]);
  const [fileInputKey, setFileInputKey] = useState(0);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    if (!isOpen) return;
    setFormat('pdf');
    setOutcome('Agreed');
    setNote('');
    setFiles([]);
    setFileInputKey((k) => k + 1);
    setError('');
  }, [isOpen, mode, sheet]);

  const handleSubmit = async (event) => {
    event.preventDefault();
    if (!sheet || submitting) return;

    if (mode === 'record' && outcome === 'Disputed' && !note.trim()) {
      setError('Vui lòng nhập nội dung báo sai của khách hàng.');
      return;
    }

    setSubmitting(true);
    setError('');
    try {
      let updated;
      if (mode === 'send') {
        updated = await sendPaymentSheetReconciliation(sheet.id, {
          format,
          note: note.trim() || null,
          expectedVersion: sheet.version,
        });
      } else {
        const formData = new FormData();
        formData.append('outcome', outcome);
        if (note.trim()) formData.append('note', note.trim());
        formData.append('expectedVersion', String(sheet.version));
        for (const file of files) {
          formData.append('files', file);
        }
        updated = await reconcilePaymentSheetManual(sheet.id, formData);
      }
      onCompleted?.(updated, mode, outcome);
    } catch (err) {
      setError(err?.message ?? 'Thao tác đối soát thất bại.');
    } finally {
      setSubmitting(false);
    }
  };

  const isSend = mode === 'send';

  return (
    <Modal
      isOpen={isOpen}
      onClose={() => {
        if (!submitting) onClose();
      }}
      title={isSend ? `Gửi đối soát bảng thanh toán ${sheet?.code ?? ''}` : `Ghi nhận kết quả đối soát ${sheet?.code ?? ''}`}
      footer={
        <>
          <Button variant="secondary" disabled={submitting} onClick={onClose}>
            Hủy
          </Button>
          <Button type="submit" form="reconcile-payment-sheet-form" icon={isSend ? Send : CheckCircle2} disabled={submitting}>
            {submitting ? 'Đang xử lý…' : isSend ? 'Gửi đối soát' : 'Xác nhận kết quả'}
          </Button>
        </>
      }
    >
      <form id="reconcile-payment-sheet-form" onSubmit={handleSubmit} className="space-y-4 text-sm">
        {error && <AlertBanner type="error" title="Không thể thực hiện" message={error} />}

        {isSend ? (
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1">Định dạng tệp gửi khách hàng</label>
            <select
              value={format}
              onChange={(e) => setFormat(e.target.value)}
              className="w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-teal-600 focus:outline-none"
            >
              <option value="pdf">PDF (.pdf)</option>
              <option value="xlsx">Excel (.xlsx)</option>
            </select>
          </div>
        ) : (
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1">Kết quả phản hồi của khách hàng</label>
            <select
              value={outcome}
              onChange={(e) => setOutcome(e.target.value)}
              className="w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-teal-600 focus:outline-none"
            >
              <option value="Agreed">Khách hàng đồng ý</option>
              <option value="Disputed">Khách hàng báo sai</option>
            </select>
          </div>
        )}

        <div>
          <label className="block text-xs font-semibold text-slate-700 mb-1">
            {isSend ? 'Ghi chú gửi khách hàng (tùy chọn)' : outcome === 'Disputed' ? 'Nội dung báo sai *' : 'Ghi chú xác nhận (tùy chọn)'}
          </label>
          <textarea
            rows={3}
            maxLength={1000}
            required={!isSend && outcome === 'Disputed'}
            value={note}
            onChange={(e) => setNote(e.target.value)}
            placeholder={isSend ? 'Ghi chú kèm theo khi gửi đối soát...' : 'Nhập nội dung phản hồi từ khách hàng...'}
            className="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900 focus:border-teal-600 focus:outline-none"
          />
        </div>

        {!isSend && (
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1">Tệp xác nhận đính kèm (tùy chọn)</label>
            <input
              key={fileInputKey}
              type="file"
              multiple
              onChange={(e) => setFiles(Array.from(e.target.files ?? []))}
              className="text-xs text-slate-600"
            />
          </div>
        )}
      </form>
    </Modal>
  );
}
