// Đọc, ghi và dọn bản nháp form trong localStorage (PB-69, TASK-112). Dùng qua hook useFormDraft, không gọi trực tiếp từ trang.

const KEY_PREFIX = 'qtkd.formDraft.v1';
const NEW_RECORD = 'new';
const PASSWORD_FIELD = /password|passwd|pwd|passcode|mat_?khau/i;

export const DRAFT_TTL_MS = 7 * 24 * 60 * 60 * 1000;

const isFile = (value) => typeof Blob !== 'undefined' && value instanceof Blob;
const isFileList = (value) => typeof FileList !== 'undefined' && value instanceof FileList;

/** Khóa tách theo người dùng, form và hồ sơ; tạo mới dùng khóa riêng "new". */
export function draftStorageKey(ownerId, formKey, recordId) {
  return [KEY_PREFIX, ownerId, formKey, recordId || NEW_RECORD].map((part) => encodeURIComponent(part)).join(':');
}

/** Bỏ trường mật khẩu và tệp chưa tải lên; tên tệp được giữ riêng để nhắc người dùng chọn lại. */
export function sanitizeDraftValues(values, excludeFields = []) {
  const fileNames = [];

  function visit(value) {
    if (isFile(value)) {
      fileNames.push(value.name || 'Tệp chưa đặt tên');
      return undefined;
    }
    if (isFileList(value)) return visit([...value]);
    if (Array.isArray(value)) return value.map(visit).filter((item) => item !== undefined);
    if (value && typeof value === 'object' && !(value instanceof Date)) {
      return Object.fromEntries(Object.entries(value)
        .filter(([key]) => !PASSWORD_FIELD.test(key) && !excludeFields.includes(key))
        .map(([key, item]) => [key, visit(item)])
        .filter(([, item]) => item !== undefined));
    }
    return value;
  }

  return { values: visit(values), fileNames };
}

/** Chuỗi so sánh nội dung form; tệp được nhận diện theo tên, dung lượng và thời điểm sửa. */
export function serializeFormValues(values) {
  return JSON.stringify(values, (_key, value) => {
    if (isFile(value)) return { file: value.name, size: value.size, lastModified: value.lastModified };
    if (isFileList(value)) return [...value];
    return value;
  });
}

function parseEntry(raw, now) {
  try {
    const entry = JSON.parse(raw);
    const age = now - entry.savedAt;
    if (!Number.isFinite(age) || age >= DRAFT_TTL_MS || entry.values == null) return null;
    return { savedAt: entry.savedAt, values: entry.values, fileNames: entry.fileNames ?? [] };
  } catch {
    return null;
  }
}

/** Trả về { savedAt, values, fileNames } hoặc null; bản hỏng hoặc quá 7 ngày bị xóa luôn. */
export function readDraft(key, now = Date.now()) {
  try {
    const raw = localStorage.getItem(key);
    if (raw === null) return null;
    const draft = parseEntry(raw, now);
    if (!draft) localStorage.removeItem(key);
    return draft;
  } catch {
    return null;
  }
}

/** Trả về thời điểm lưu, hoặc null khi trình duyệt không cho lưu (hết dung lượng, bị chặn). */
export function writeDraft(key, values, { excludeFields, missingFiles = [], now = Date.now() } = {}) {
  try {
    const draft = sanitizeDraftValues(values, excludeFields);
    // Vừa khôi phục mà chưa chọn lại tệp thì vẫn nhớ tên tệp cũ để lần sau còn nhắc.
    if (draft.fileNames.length === 0) draft.fileNames = missingFiles;
    localStorage.setItem(key, JSON.stringify({ savedAt: now, ...draft }));
    return now;
  } catch {
    return null;
  }
}

export function removeDraft(key) {
  try {
    localStorage.removeItem(key);
  } catch {
    // Trình duyệt chặn localStorage thì cũng không có bản nháp để xóa.
  }
}

/** Dọn bản nháp quá hạn của mọi form và mọi người dùng trên trình duyệt này. */
export function purgeExpiredDrafts(now = Date.now()) {
  try {
    Object.keys(localStorage)
      .filter((key) => key.startsWith(`${KEY_PREFIX}:`))
      .forEach((key) => readDraft(key, now));
  } catch {
    // Không đọc được localStorage thì bỏ qua.
  }
}

/** "14:05", kèm ngày khi bản nháp không phải của hôm nay. */
export function formatDraftTime(savedAt, now = Date.now()) {
  const date = new Date(savedAt);
  const time = date.toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit', hour12: false });
  if (date.toDateString() === new Date(now).toDateString()) return time;
  return `${time} ngày ${date.toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' })}`;
}
