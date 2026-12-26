import React from 'react';
import { formatDraftTime } from '../../services/formDraftStorage';
import AlertBanner from './AlertBanner';
import Button from './Button';

const fileReminder = (fileNames) => `Tệp đính kèm không nằm trong bản nháp. Hãy chọn lại: ${fileNames.join(', ')}.`;

/** Đặt ở đầu form; `formDraft` là kết quả của useFormDraft. */
export default function FormDraftBanner({ formDraft, className = '' }) {
  const { draft, savedAt, saveFailed, missingFiles, isDirty, restoreDraft, discardDraft } = formDraft;

  if (draft) {
    return (
      <AlertBanner type="info" title={`Có bản nháp lúc ${formatDraftTime(draft.savedAt)}`} className={className}>
        <p className="mt-0.5 text-sm">
          {isDirty
            ? 'Nội dung bạn vừa nhập chưa được lưu nháp. Hãy chọn Khôi phục để thay bằng bản nháp, hoặc Bỏ nháp để giữ nội dung đang nhập.'
            : 'Bạn đã nhập dở form này nhưng chưa lưu.'}
        </p>
        {draft.fileNames.length > 0 && <p className="mt-1 text-sm">{fileReminder(draft.fileNames)}</p>}
        <div className="mt-3 flex flex-wrap gap-2">
          <Button size="sm" onClick={restoreDraft}>Khôi phục</Button>
          <Button size="sm" variant="secondary" onClick={discardDraft}>Bỏ nháp</Button>
        </div>
      </AlertBanner>
    );
  }

  return (
    <div className={`space-y-2 ${className}`}>
      {missingFiles.length > 0 && <AlertBanner type="warning" title="Cần chọn lại tệp đính kèm" message={fileReminder(missingFiles)} />}
      {saveFailed && (
        <AlertBanner type="warning" title="Không lưu được bản nháp" message="Trình duyệt không cho lưu nháp. Hãy lưu hồ sơ trước khi rời trang." />
      )}
      <p role="status" className="text-xs text-[#64748B] tabular-nums">
        {savedAt && !saveFailed ? `Đã lưu nháp lúc ${formatDraftTime(savedAt)}` : ''}
      </p>
    </div>
  );
}
