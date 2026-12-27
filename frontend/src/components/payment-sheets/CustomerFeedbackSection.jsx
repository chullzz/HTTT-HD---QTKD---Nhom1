import React, { useState } from 'react';
import { Download } from 'lucide-react';
import Button from '../ui/Button';
import { showToast } from '../../services/feedback';
import { downloadCustomerFeedbackAttachment } from '../../services/paymentSheetApi';

const formatDateTime = (value) =>
  new Date(value).toLocaleString('vi-VN', { dateStyle: 'short', timeStyle: 'short' });

/** Phản hồi báo sai Khách hàng gửi từ Cổng khách hàng, để Kế toán sửa rồi gửi đối soát lại (UC-40 A9, UC-54). */
export default function CustomerFeedbackSection({ sheet }) {
  const [downloadingId, setDownloadingId] = useState(null);
  const feedbacks = sheet.customerFeedbacks ?? [];
  if (feedbacks.length === 0) return null;

  const handleDownload = async (attachment) => {
    setDownloadingId(attachment.id);
    try {
      await downloadCustomerFeedbackAttachment(sheet.id, attachment);
    } catch (err) {
      showToast({ type: 'error', title: 'Không tải được tệp minh chứng', message: err?.message });
    } finally {
      setDownloadingId(null);
    }
  };

  return (
    <section className="rounded-xl border border-slate-200 bg-white p-6">
      <h2 className="text-lg font-semibold text-slate-900">Phản hồi từ Cổng khách hàng</h2>
      <ul className="mt-3 divide-y divide-slate-100 text-sm">
        {feedbacks.map((feedback) => (
          <li key={feedback.id} className="py-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span className="font-mono font-semibold text-slate-900">{feedback.requestCode}</span>
              <span className="text-xs tabular-nums text-slate-500">{formatDateTime(feedback.createdAt)}</span>
            </div>
            <div className="mt-1 font-medium text-amber-800">
              {feedback.feedbackTypeLabel}
              {feedback.targetSection && ` — ${feedback.targetSection}`}
            </div>
            <p className="mt-1 whitespace-pre-wrap break-words text-slate-700">{feedback.content}</p>
            {feedback.attachments.length > 0 && (
              <div className="mt-2 flex flex-wrap gap-2">
                {feedback.attachments.map((attachment) => (
                  <Button
                    key={attachment.id}
                    variant="secondary"
                    icon={Download}
                    disabled={downloadingId === attachment.id}
                    onClick={() => handleDownload(attachment)}
                  >
                    {attachment.fileName}
                  </Button>
                ))}
              </div>
            )}
          </li>
        ))}
      </ul>
    </section>
  );
}
