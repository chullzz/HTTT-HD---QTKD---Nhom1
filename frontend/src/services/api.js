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
  constructor(status, message) {
    super(message);
    this.status = status;
  }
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
    throw new ApiError(response.status, `${options.method ?? 'GET'} ${path} thất bại (${response.status})`);
  }
  return response.status === 204 ? null : response.json();
}
