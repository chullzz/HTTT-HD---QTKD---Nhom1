// Quản lý API backend và phiên làm việc JWT (TASK-24, PB-07).
// Thay thế đăng nhập giả Sprint 1 bằng cơ chế Bearer Token và Refresh Token Rotation.
import { ApiError, createAuthClient, toApiError } from './authClient.js';

export { ApiError };

const DEV_USER_STORAGE_KEY = 'qtkd.devUserId';

const AUTH_SESSION_PATHS = new Set([
  '/api/v1/auth/login',
  '/api/v1/auth/refresh-token',
  '/api/v1/auth/logout',
]);

export function isAuthSessionEndpoint(path) {
  const pathname = String(path ?? '').split('?')[0];
  return AUTH_SESSION_PATHS.has(pathname);
}

const internalClient = createAuthClient({
  accessTokenKey: 'qtkd.accessToken',
  refreshTokenKey: 'qtkd.refreshToken',
  userKey: 'qtkd.user',
  eventName: 'auth-changed',
  eventDetailKey: 'user',
  loginPath: '/login',
  refreshEndpoint: '/api/v1/auth/refresh-token',
  shouldSkipRefresh: isAuthSessionEndpoint,
  onErrorResponse: (error) => {
    if (error.status === 403 && error.payload?.code === 'auth.must_change_password') {
      const current = getCurrentUser();
      if (current && !current.mustChangePassword) {
        setAuthSession({ user: { ...current, mustChangePassword: true } });
      }
    }
  },
  onAfterRefresh: async (newAccessToken, existingUser) => {
    try {
      const meResponse = await fetch('/api/me', {
        headers: { Accept: 'application/json', Authorization: `Bearer ${newAccessToken}` },
      });
      if (meResponse.ok) return await meResponse.json();
    } catch {
      // Giữ thông tin người dùng hiện tại nếu /api/me tạm thời không phản hồi
    }
    return existingUser;
  },
  onSetSession: ({ user }) => {
    if (user) localStorage.setItem(DEV_USER_STORAGE_KEY, user.id);
  },
  onClearSession: () => {
    localStorage.removeItem(DEV_USER_STORAGE_KEY);
  },
});

export const getAccessToken = internalClient.getAccessToken;
export const getRefreshToken = internalClient.getRefreshToken;
export const getCurrentUser = internalClient.getUser;
export const setAuthSession = internalClient.setSession;
export const clearAuthSession = internalClient.clearSession;
export const isAuthenticated = internalClient.isAuthenticated;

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
    user: { ...payload.user, mustChangePassword: payload.mustChangePassword },
  });

  return payload;
}

export async function changePassword(currentPassword, newPassword, confirmPassword) {
  return apiFetch('/api/v1/auth/change-password', {
    method: 'POST',
    body: JSON.stringify({ currentPassword, newPassword, confirmPassword }),
  });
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

export async function refreshAuthSession() {
  const newToken = await internalClient.tryRefreshToken({ clearOnFailure: false });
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

export const apiFetch = internalClient.fetchJson;

export async function apiDownload(path, fileName) {
  const response = await internalClient.fetchWithRefresh(path);
  if (!response) return;

  if (!response.ok) {
    const err = await toApiError(response, `GET ${path} thất bại (${response.status})`);
    if (err.status === 403 && err.payload?.code === 'auth.must_change_password') {
      const current = getCurrentUser();
      if (current && !current.mustChangePassword) {
        setAuthSession({ user: { ...current, mustChangePassword: true } });
      }
    }
    throw err;
  }

  const url = URL.createObjectURL(await response.blob());
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.click();
  // Thu hồi Object URL trễ để trình duyệt kịp bắt đầu tải
  setTimeout(() => URL.revokeObjectURL(url), 60_000);
}

// Khóa / Mở khóa tài khoản (UC-22) và Đặt lại mật khẩu tạm (UC-23).
export const getUserLockPrecheck = (id) => apiFetch(`/api/v1/users/${id}/lock-precheck`);

export const lockUser = (id, reason) =>
  apiFetch(`/api/v1/users/${id}/lock`, { method: 'POST', body: JSON.stringify({ reason }) });

export const unlockUser = (id, reason) =>
  apiFetch(`/api/v1/users/${id}/unlock`, { method: 'POST', body: JSON.stringify({ reason }) });

export const resetUserPassword = (id) =>
  apiFetch(`/api/v1/users/${id}/reset-password`, { method: 'POST' });
