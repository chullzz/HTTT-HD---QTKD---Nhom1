import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { getCurrentUser } from '../services/api';
import {
  draftStorageKey,
  purgeExpiredDrafts,
  readDraft,
  removeDraft,
  sanitizeDraftValues,
  serializeFormValues,
  writeDraft,
} from '../services/formDraftStorage';
import { registerUnsavedForm } from '../services/unsavedChanges';

const SAVE_DELAY_MS = 1500;
const getInternalUserId = () => getCurrentUser()?.id ?? null;

/** Hết phiên, đăng xuất hoặc người khác đã đăng nhập: thao tác trên form không còn là của chủ nháp. */
const hasOwnerLeft = ({ ownerId, getOwnerId }) => ownerId !== null && getOwnerId() !== ownerId;

/** Tệp còn phải chọn lại: bỏ những tệp đã chọn đúng tên; đã chọn đủ số lượng thì coi như đã thay bằng tệp khác. */
function findMissingFiles(restoredFiles, pickedFiles) {
  if (pickedFiles.length >= restoredFiles.length) return [];
  return restoredFiles.filter((name) => !pickedFiles.includes(name));
}

/**
 * Tự lưu nháp form vào trình duyệt và báo "còn thay đổi chưa lưu" cho UnsavedChangesGuard. Cách dùng: DESIGN.md, mục Tự lưu nháp.
 *
 * @param {string} formKey tên form, ví dụ 'contract'
 * @param {string|null} recordId id Hồ sơ đang sửa; để trống khi tạo mới
 * @param {object} options
 * @param {object} options.values nội dung form hiện tại
 * @param {object|null} options.initialValues nội dung lúc mở form, không đổi giữa các lần render; null khi đang tải hoặc chỉ xem
 * @param {(values: object) => void} options.onRestore nhận nội dung nháp để đưa vào form
 * @param {string} [options.recordParam] tham số query chứa id Hồ sơ, ví dụ 'id' với /khach-hang?id=...; đổi giá trị thì hỏi như rời trang
 * @param {string[]} [options.excludeFields] trường không lưu, ngoài mật khẩu
 * @param {() => string|null} [options.getOwnerId] id người dùng; Cổng khách hàng truyền hàm riêng
 */
export default function useFormDraft(formKey, recordId, {
  values,
  initialValues,
  onRestore,
  recordParam,
  excludeFields,
  getOwnerId = getInternalUserId,
}) {
  const ready = initialValues != null;
  const formId = `${formKey}:${recordId || ''}`;
  // Chủ nháp chốt lúc mở form: người khác đăng nhập ở tab khác thì nội dung này vẫn thuộc người đã nhập.
  const openedForm = ready ? formId : null;
  const [owner, setOwner] = useState(() => ({ openedForm, id: getOwnerId() ?? null }));
  if (owner.openedForm !== openedForm) setOwner({ openedForm, id: getOwnerId() ?? null });
  const ownerId = owner.id;
  const storageKey = ready && ownerId ? draftStorageKey(ownerId, formKey, recordId) : null;
  const serialized = ready ? serializeFormValues(values) : null;
  const initialSerialized = ready ? serializeFormValues(initialValues) : null;

  // Mốc "đã lưu": theo initialValues khi nội dung gốc đổi, theo nội dung đang có khi chuyển sang hồ sơ khác.
  const [saved, setSaved] = useState({ formId, initialSerialized, content: initialSerialized });
  if (saved.formId !== formId || saved.initialSerialized !== initialSerialized) {
    setSaved({
      formId,
      initialSerialized,
      content: saved.initialSerialized !== initialSerialized ? initialSerialized : serialized,
    });
  }
  const isDirty = ready && serialized !== saved.content && serialized !== initialSerialized;

  const [draft, setDraft] = useState(null);
  const [savedAt, setSavedAt] = useState(null);
  const [saveFailed, setSaveFailed] = useState(false);
  const [restoredFiles, setRestoredFiles] = useState([]);
  const missingFiles = restoredFiles.length > 0
    ? findMissingFiles(restoredFiles, sanitizeDraftValues(values, excludeFields).fileNames)
    : restoredFiles;

  const latest = useRef({});
  const writtenContent = useRef(null);
  // Layout effect: phần dọn của lần render trước chạy trước khi `latest` bị thay, nên vẫn ghi đúng nội dung vào đúng khóa cũ.
  useLayoutEffect(() => {
    latest.current = {
      storageKey,
      ownerId,
      getOwnerId,
      values,
      serialized,
      isDirty,
      recordParam,
      excludeFields,
      missingFiles,
      onRestore,
      hasPendingDraft: Boolean(draft),
    };
  });

  /** Ghi ngay; trả về true khi nội dung hiện tại đã có bản nháp hoặc không có gì để ghi. */
  const flush = useCallback(() => {
    const now = latest.current;
    if (!now.isDirty) return true;
    // Chưa chọn Khôi phục hay Bỏ nháp thì không ghi đè bản nháp cũ.
    if (!now.storageKey || now.hasPendingDraft) return false;
    if (writtenContent.current === now.serialized) return true;
    const time = writeDraft(now.storageKey, now.values, {
      excludeFields: now.excludeFields,
      missingFiles: now.missingFiles,
    });
    setSaveFailed(time === null);
    if (time === null) return false;
    writtenContent.current = now.serialized;
    setSavedAt(time);
    return true;
  }, []);

  useLayoutEffect(() => {
    writtenContent.current = null;
    setSavedAt(null);
    setRestoredFiles([]);
    setSaveFailed(false);
    if (storageKey) purgeExpiredDrafts();
    setDraft(storageKey ? readDraft(storageKey) : null);
    return () => { flush(); };
  }, [storageKey, flush]);

  useEffect(() => {
    if (!storageKey || draft) return undefined;
    if (!isDirty) {
      // Người dùng tự sửa về nội dung ban đầu: bản nháp vừa ghi không còn ý nghĩa.
      if (writtenContent.current !== null && !hasOwnerLeft(latest.current)) {
        removeDraft(storageKey);
        writtenContent.current = null;
        setSavedAt(null);
      }
      return undefined;
    }
    const timer = setTimeout(flush, SAVE_DELAY_MS);
    return () => clearTimeout(timer);
  }, [storageKey, serialized, isDirty, draft, flush]);

  useEffect(() => registerUnsavedForm({
    // Đã đăng xuất hoặc hết phiên thì không giữ người dùng lại; bản nháp vẫn còn.
    isDirty: () => Boolean(latest.current.isDirty) && !hasOwnerLeft(latest.current),
    getRecordParam: () => latest.current.recordParam,
    flush,
  }), [flush]);

  const restoreDraft = useCallback(() => {
    if (!draft) return;
    latest.current.onRestore(draft.values);
    setRestoredFiles(draft.fileNames);
    setSavedAt(draft.savedAt);
    setDraft(null);
  }, [draft]);

  const discardDraft = useCallback(() => {
    if (latest.current.storageKey) removeDraft(latest.current.storageKey);
    setDraft(null);
  }, []);

  /** Gọi sau khi lưu hoặc gửi thành công, trước khi chuyển trang. */
  const clearDraft = useCallback(() => {
    const now = latest.current;
    // Hết phiên thì apiFetch trả về null thay vì ném lỗi, nên trang vẫn gọi tới đây dù chưa lưu được.
    if (hasOwnerLeft(now)) {
      flush();
      return;
    }
    if (now.storageKey) removeDraft(now.storageKey);
    now.isDirty = false;
    writtenContent.current = null;
    setSaved((current) => ({ ...current, content: now.serialized }));
    setDraft(null);
    setSavedAt(null);
    setRestoredFiles([]);
    setSaveFailed(false);
  }, [flush]);

  return { draft, savedAt, saveFailed, missingFiles, isDirty, restoreDraft, discardDraft, clearDraft };
}
