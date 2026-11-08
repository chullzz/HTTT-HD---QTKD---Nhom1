// Gọi API backend. Mọi request đi qua đây để tự gắn người dùng hiện tại.
//
// Sprint 1 dùng đăng nhập giả: người dùng chọn vai ở ô "Đang đóng vai", id được lưu trong trình duyệt
// và gửi kèm header X-Dev-User. Sprint 2 (PB-07) thay bằng đăng nhập thật, chỉ cần sửa file này.

const DEV_USER_STORAGE_KEY = 'qtkd.devUserId';
const DEV_USER_HEADER = 'X-Dev-User';

export function getDevUserId() {
  try {
    return localStorage.getItem(DEV_USER_STORAGE_KEY);
  } catch {
    return null;
  }
}

export function setDevUserId(userId) {
  try {
    localStorage.setItem(DEV_USER_STORAGE_KEY, userId);
  } catch {
    // Trình duyệt chặn lưu trữ: vai chỉ giữ trong phiên hiện tại.
  }
}

export class ApiError extends Error {
  // errors: lỗi theo từng ô khi backend trả 400 (ví dụ { startDate: '...', value: '...' }); khóa luôn là camelCase.
  constructor(status, message, errors = {}) {
    super(message);
    this.status = status;
    this.errors = errors;
  }
}

// Chuyển phần "errors" của ValidationProblemDetails ({ Khoa: ['loi 1', 'loi 2'] }) thành { khoa: 'loi 1 loi 2' }.
function toFieldErrors(problem) {
  const fieldErrors = {};
  for (const [key, messages] of Object.entries(problem?.errors ?? {})) {
    const field = key.charAt(0).toLowerCase() + key.slice(1);
    fieldErrors[field] = Array.isArray(messages) ? messages.join(' ') : String(messages);
  }
  return fieldErrors;
}

export async function apiFetch(path, options = {}) {
  const headers = { Accept: 'application/json', ...options.headers };
  const devUserId = getDevUserId();
  if (devUserId) {
    headers[DEV_USER_HEADER] = devUserId;
  }
  if (options.body && !(options.body instanceof FormData)) {
    headers['Content-Type'] = 'application/json';
  }

  const response = await fetch(path, { ...options, headers });
  if (!response.ok) {
    throw await toApiError(response, path, options.method);
  }
  return response.status === 204 ? null : response.json();
}

// Tải tệp qua API rồi lưu về máy; dùng fetch vì thẻ <a> không gửi được header người dùng.
export async function apiDownload(path, fileName) {
  const devUserId = getDevUserId();
  const response = await fetch(path, { headers: devUserId ? { [DEV_USER_HEADER]: devUserId } : {} });
  if (!response.ok) {
    throw await toApiError(response, path);
  }
  const url = URL.createObjectURL(await response.blob());
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.click();
  URL.revokeObjectURL(url);
}

async function toApiError(response, path, method = 'GET') {
  let problem = null;
  try {
    problem = await response.json();
  } catch {
    // Phản hồi lỗi không có nội dung JSON: dùng thông báo mặc định bên dưới.
  }
  return new ApiError(
    response.status,
    problem?.detail ?? `${method} ${path} thất bại (${response.status})`,
    toFieldErrors(problem),
  );
}
