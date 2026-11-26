// Quản lý API backend và phiên làm việc JWT (TASK-24, PB-07).
// Thay thế đăng nhập giả Sprint 1 bằng cơ chế Bearer Token và Refresh Token Rotation.

const ACCESS_TOKEN_KEY = 'qtkd.accessToken';
const REFRESH_TOKEN_KEY = 'qtkd.refreshToken';
const USER_KEY = 'qtkd.user';
const DEV_USER_STORAGE_KEY = 'qtkd.devUserId';

export function getAccessToken() {
  try {
    return localStorage.getItem(ACCESS_TOKEN_KEY);
  } catch {
    return null;
  }
}

export function getRefreshToken() {
  try {
    return localStorage.getItem(REFRESH_TOKEN_KEY);
  } catch {
    return null;
  }
}

export function getCurrentUser() {
  try {
    const raw = localStorage.getItem(USER_KEY);
    return raw ? JSON.parse(raw) : null;
  } catch {
    return null;
  }
}

export function setAuthSession({ accessToken, refreshToken, user }) {
  try {
    if (accessToken) localStorage.setItem(ACCESS_TOKEN_KEY, accessToken);
    if (refreshToken) localStorage.setItem(REFRESH_TOKEN_KEY, refreshToken);
    if (user) {
      localStorage.setItem(USER_KEY, JSON.stringify(user));
      // Đồng bộ devUserId cũ để các hook cũ không lỗi
      localStorage.setItem(DEV_USER_STORAGE_KEY, user.id);
    }
    window.dispatchEvent(new CustomEvent('auth-changed', { detail: { user } }));
  } catch {
    // Trình duyệt chặn lưu trữ
  }
}

export function clearAuthSession() {
  try {
    localStorage.removeItem(ACCESS_TOKEN_KEY);
    localStorage.removeItem(REFRESH_TOKEN_KEY);
    localStorage.removeItem(USER_KEY);
    localStorage.removeItem(DEV_USER_STORAGE_KEY);
    window.dispatchEvent(new CustomEvent('auth-changed', { detail: { user: null } }));
  } catch {
    // Trình duyệt chặn lưu trữ
  }
}

export function isAuthenticated() {
  return Boolean(getAccessToken());
}

// Tương thích ngược với các component Sprint 1 (CustomerPage, useDevUserId...)
export function getDevUserId() {
  return getCurrentUser()?.id ?? localStorage.getItem(DEV_USER_STORAGE_KEY);
}

export function setDevUserId(userId) {
  try {
    localStorage.setItem(DEV_USER_STORAGE_KEY, userId);
  } catch {
    // Trình duyệt chặn lưu trữ
  }
}

export class ApiError extends Error {
  constructor(status, message, payload = null) {
    super(message);
    this.status = status;
    this.payload = payload;
    this.errors = toFieldErrors(payload);
  }
}

function toFieldErrors(problem) {
  const fieldErrors = {};
  for (const [key, messages] of Object.entries(problem?.errors ?? {})) {
    const field = key.charAt(0).toLowerCase() + key.slice(1);
    fieldErrors[field] = Array.isArray(messages) ? messages.join(' ') : String(messages);
  }
  return fieldErrors;
}

let isRefreshing = false;
let refreshSubscribers = [];

function subscribeTokenRefresh(cb) {
  refreshSubscribers.push(cb);
}

function onRefreshed(token) {
  refreshSubscribers.forEach((cb) => cb(token));
  refreshSubscribers = [];
}

export async function login(usernameOrEmail, password) {
  const response = await fetch('/api/v1/auth/login', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
    body: JSON.stringify({ usernameOrEmail, password }),
  });

  const payload = await response.json().catch(() => null);

  if (!response.ok) {
    throw new ApiError(
      response.status,
      payload?.detail ?? payload?.title ?? 'Đăng nhập không thành công.',
      payload
    );
  }

  setAuthSession({
    accessToken: payload.accessToken,
    refreshToken: payload.refreshToken,
    user: payload.user,
  });

  return payload;
}

export async function logout() {
  const refreshToken = getRefreshToken();
  const token = getAccessToken();

  try {
    await fetch('/api/v1/auth/logout', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
      },
      body: JSON.stringify({ refreshToken }),
    });
  } catch {
    // Khả năng chịu lỗi theo UC-07.3: Mất mạng vẫn xóa token cục bộ
  } finally {
    clearAuthSession();
    window.location.href = '/login';
  }
}

async function tryRefreshToken({ clearOnFailure = true } = {}) {
  const refreshToken = getRefreshToken();
  if (!refreshToken) return null;

  try {
    const response = await fetch('/api/v1/auth/refresh-token', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
      body: JSON.stringify({ refreshToken }),
    });

    if (!response.ok) {
      if (clearOnFailure) clearAuthSession();
      return null;
    }

    const data = await response.json();
    let refreshedUser = getCurrentUser();
    try {
      const meResponse = await fetch('/api/me', {
        headers: { Accept: 'application/json', Authorization: `Bearer ${data.accessToken}` },
      });
      if (meResponse.ok) {
        refreshedUser = await meResponse.json();
      }
    } catch {
      // Giữ thông tin người dùng hiện tại nếu /api/me tạm thời không phản hồi
    }

    setAuthSession({
      accessToken: data.accessToken,
      refreshToken: data.refreshToken,
      user: refreshedUser,
    });

    return data.accessToken;
  } catch {
    if (clearOnFailure) clearAuthSession();
    return null;
  }
}

export async function refreshAuthSession() {
  const newToken = await tryRefreshToken({ clearOnFailure: false });
  return Boolean(newToken);
}

export async function refreshCurrentUser() {
  const token = getAccessToken();
  if (!token) return null;
  const user = await apiFetch('/api/me');
  if (user) {
    setAuthSession({ user });
  }
  return user;
}

export async function apiFetch(path, options = {}) {
  const headers = { Accept: 'application/json', ...options.headers };
  const token = getAccessToken();
  if (token) {
    headers.Authorization = `Bearer ${token}`;
  }

  if (options.body && !(options.body instanceof FormData)) {
    headers['Content-Type'] = 'application/json';
  }

  const response = await fetch(path, { ...options, headers });

  // Tự động gia hạn phiên ngầm nếu Access Token hết hạn (401)
  if (response.status === 401 && !path.startsWith('/api/v1/auth/')) {
    if (!isRefreshing) {
      isRefreshing = true;
      const newToken = await tryRefreshToken();
      isRefreshing = false;

      if (newToken) {
        onRefreshed(newToken);
        headers.Authorization = `Bearer ${newToken}`;
        const retryResponse = await fetch(path, { ...options, headers });
        if (!retryResponse.ok) {
          const payload = await retryResponse.json().catch(() => null);
          throw new ApiError(retryResponse.status, payload?.detail ?? payload?.title ?? `${options.method ?? 'GET'} ${path} thất bại (${retryResponse.status})`, payload);
        }
        return retryResponse.status === 204 ? null : retryResponse.json();
      } else {
        // Gia hạn thất bại -> chuyển về trang đăng nhập
        if (window.location.pathname !== '/login') {
          window.location.href = '/login';
        }
      }
    } else {
      // Chờ request refresh đang chạy hoàn tất rồi thử lại
      return new Promise((resolve, reject) => {
        subscribeTokenRefresh(async (newToken) => {
          if (!newToken) {
            reject(new ApiError(401, 'Phiên làm việc đã hết hạn.'));
            return;
          }
          headers.Authorization = `Bearer ${newToken}`;
          try {
            const retryResponse = await fetch(path, { ...options, headers });
            if (!retryResponse.ok) {
              const payload = await retryResponse.json().catch(() => null);
              reject(new ApiError(retryResponse.status, payload?.detail ?? payload?.title ?? `${options.method ?? 'GET'} ${path} thất bại (${retryResponse.status})`, payload));
              return;
            }
            resolve(retryResponse.status === 204 ? null : retryResponse.json());
          } catch (err) {
            reject(err);
          }
        });
      });
    }
  }

  if (!response.ok) {
    const payload = await response.json().catch(() => null);
    throw new ApiError(
      response.status,
      payload?.detail ?? payload?.title ?? `${options.method ?? 'GET'} ${path} thất bại (${response.status})`,
      payload
    );
  }

  return response.status === 204 ? null : response.json();
}

export async function apiDownload(path, fileName) {
  const doFetch = (accessToken) =>
    fetch(path, {
      headers: accessToken ? { Authorization: `Bearer ${accessToken}` } : {},
    });

  let response = await doFetch(getAccessToken());

  // Tự động gia hạn phiên nếu access token hết hạn (giống apiFetch)
  if (response.status === 401 && !path.startsWith('/api/v1/auth/')) {
    // Dùng chung lượt refresh với apiFetch vì refresh token chỉ dùng được một lần
    let newToken;
    if (isRefreshing) {
      newToken = await new Promise((resolve) => subscribeTokenRefresh(resolve));
    } else {
      isRefreshing = true;
      newToken = await tryRefreshToken();
      isRefreshing = false;
      onRefreshed(newToken);
    }
    if (newToken) {
      response = await doFetch(newToken);
    } else {
      if (window.location.pathname !== '/login') {
        window.location.href = '/login';
      }
      return;
    }
  }

  if (!response.ok) {
    const payload = await response.json().catch(() => null);
    throw new ApiError(response.status, payload?.detail ?? payload?.title ?? `GET ${path} thất bại (${response.status})`, payload);
  }

  const url = URL.createObjectURL(await response.blob());
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.click();
  // Thu hồi Object URL trễ để trình duyệt kịp bắt đầu tải
  setTimeout(() => URL.revokeObjectURL(url), 60_000);
}
