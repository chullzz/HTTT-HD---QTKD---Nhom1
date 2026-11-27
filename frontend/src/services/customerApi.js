// Cổng khách hàng (TASK-24.1, PB-07): phiên đăng nhập của Tài khoản khách hàng tách khỏi phiên
// nhân viên nội bộ (services/api.js). Email có thể trùng giữa hai bảng nên hai phiên không dùng chung.
import { ApiError } from './api';

const ACCESS_TOKEN_KEY = 'qtkd.customerAccessToken';
const REFRESH_TOKEN_KEY = 'qtkd.customerRefreshToken';
const ACCOUNT_KEY = 'qtkd.customerAccount';

const PORTAL_LOGIN_PATH = '/cong-khach-hang/dang-nhap';

function read(key) {
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
}

export function getCustomerAccessToken() {
  return read(ACCESS_TOKEN_KEY);
}

export function getCustomerRefreshToken() {
  return read(REFRESH_TOKEN_KEY);
}

export function getCustomerAccount() {
  try {
    const raw = read(ACCOUNT_KEY);
    return raw ? JSON.parse(raw) : null;
  } catch {
    return null;
  }
}

export function isCustomerAuthenticated() {
  return Boolean(getCustomerAccessToken());
}

export function setCustomerSession({ accessToken, refreshToken, account }) {
  try {
    if (accessToken) localStorage.setItem(ACCESS_TOKEN_KEY, accessToken);
    if (refreshToken) localStorage.setItem(REFRESH_TOKEN_KEY, refreshToken);
    if (account) localStorage.setItem(ACCOUNT_KEY, JSON.stringify(account));
    window.dispatchEvent(new CustomEvent('customer-auth-changed', { detail: { account } }));
  } catch {
    // Trình duyệt chặn lưu trữ
  }
}

export function clearCustomerSession() {
  try {
    localStorage.removeItem(ACCESS_TOKEN_KEY);
    localStorage.removeItem(REFRESH_TOKEN_KEY);
    localStorage.removeItem(ACCOUNT_KEY);
    window.dispatchEvent(new CustomEvent('customer-auth-changed', { detail: { account: null } }));
  } catch {
    // Trình duyệt chặn lưu trữ
  }
}

async function toError(response) {
  const payload = await response.json().catch(() => null);
  return new ApiError(
    response.status,
    payload?.detail ?? payload?.title ?? 'Yêu cầu không thành công.',
    payload
  );
}

export async function registerCustomerAccount(input) {
  const response = await fetch('/api/v1/customer-portal/accounts', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
    body: JSON.stringify(input),
  });

  if (!response.ok) throw await toError(response);
  return response.json();
}

export async function activateCustomerAccount(token) {
  const response = await fetch('/api/v1/customer-portal/accounts/activate', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
    body: JSON.stringify({ token }),
  });

  if (!response.ok) throw await toError(response);
  return response.json();
}

export async function resendActivationEmail(email) {
  const response = await fetch('/api/v1/customer-portal/accounts/resend-activation', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
    body: JSON.stringify({ email }),
  });

  if (!response.ok) throw await toError(response);
  return response.json();
}

export async function customerLogin(email, password) {
  const response = await fetch('/api/v1/customer-portal/auth/login', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
    body: JSON.stringify({ email, password }),
  });

  if (!response.ok) throw await toError(response);

  const payload = await response.json();
  setCustomerSession({
    accessToken: payload.accessToken,
    refreshToken: payload.refreshToken,
    account: payload.account,
  });
  return payload;
}

export async function customerLogout() {
  const refreshToken = getCustomerRefreshToken();
  const accessToken = getCustomerAccessToken();
  try {
    await fetch('/api/v1/customer-portal/auth/logout', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
      },
      body: JSON.stringify({ refreshToken }),
    });
  } catch {
    // Mất mạng vẫn xóa phiên cục bộ (UC-07.3)
  } finally {
    clearCustomerSession();
  }
}

let refreshPromise = null;

async function refreshCustomerToken() {
  const refreshToken = getCustomerRefreshToken();
  if (!refreshToken) return null;

  if (!refreshPromise) {
    refreshPromise = (async () => {
      try {
        const response = await fetch('/api/v1/customer-portal/auth/refresh-token', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
          body: JSON.stringify({ refreshToken }),
        });

        if (!response.ok) {
          clearCustomerSession();
          return null;
        }

        const data = await response.json();
        setCustomerSession({
          accessToken: data.accessToken,
          refreshToken: data.refreshToken,
          account: getCustomerAccount(),
        });
        return data.accessToken;
      } catch {
        clearCustomerSession();
        return null;
      } finally {
        refreshPromise = null;
      }
    })();
  }

  return refreshPromise;
}

export async function customerFetch(path, options = {}) {
  const headers = { Accept: 'application/json', ...options.headers };
  const token = getCustomerAccessToken();
  if (token) headers.Authorization = `Bearer ${token}`;

  if (options.body && !(options.body instanceof FormData)) {
    headers['Content-Type'] = 'application/json';
  }

  let response = await fetch(path, { ...options, headers });

  if (response.status === 401) {
    const newToken = await refreshCustomerToken();
    if (newToken) {
      headers.Authorization = `Bearer ${newToken}`;
      response = await fetch(path, { ...options, headers });
    } else if (window.location.pathname !== PORTAL_LOGIN_PATH) {
      window.location.href = PORTAL_LOGIN_PATH;
      return null;
    }
  }

  if (!response.ok) throw await toError(response);
  return response.status === 204 ? null : response.json();
}
