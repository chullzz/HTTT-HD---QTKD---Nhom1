// Cổng khách hàng (TASK-24.1, PB-07): phiên đăng nhập của Tài khoản khách hàng tách khỏi phiên
// nhân viên nội bộ (services/api.js). Email có thể trùng giữa hai bảng nên hai phiên không dùng chung.
import { createAuthClient, toApiError } from './authClient.js';

const customerClient = createAuthClient({
  accessTokenKey: 'qtkd.customerAccessToken',
  refreshTokenKey: 'qtkd.customerRefreshToken',
  userKey: 'qtkd.customerAccount',
  eventName: 'customer-auth-changed',
  eventDetailKey: 'account',
  loginPath: '/cong-khach-hang/dang-nhap',
  refreshEndpoint: '/api/v1/customer-portal/auth/refresh-token',
  skipRefreshPrefix: '/api/v1/customer-portal/auth/',
  includeRedirectOnLogin: true,
});

export const getCustomerAccessToken = customerClient.getAccessToken;
export const getCustomerRefreshToken = customerClient.getRefreshToken;
export const getCustomerAccount = customerClient.getUser;
export const isCustomerAuthenticated = customerClient.isAuthenticated;

export function setCustomerSession({ accessToken, refreshToken, account }) {
  customerClient.setSession({ accessToken, refreshToken, user: account });
}

export const clearCustomerSession = customerClient.clearSession;
export const customerFetch = customerClient.fetchJson;
export const customerFetchWithRefresh = customerClient.fetchWithRefresh;

export function getCustomerPriceLists(
  { includeHistory = false, contractId = '', serviceGroupId = '' } = {},
  options
) {
  const params = new URLSearchParams();
  if (includeHistory) params.set('includeHistory', 'true');
  if (contractId) params.set('contractId', contractId);
  if (serviceGroupId) params.set('serviceGroupId', serviceGroupId);
  const query = params.toString();
  return customerFetch(`/api/v1/customer-portal/price-lists${query ? `?${query}` : ''}`, options);
}

export function getCustomerPriceListDetail(id, options) {
  return customerFetch(`/api/v1/customer-portal/price-lists/${encodeURIComponent(id)}`, options);
}

export function getCustomerPriceListVersions(id, options) {
  return customerFetch(`/api/v1/customer-portal/price-lists/${encodeURIComponent(id)}/versions`, options);
}

async function postJson(path, body) {
  const response = await fetch(path, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
    body: JSON.stringify(body),
  });

  if (!response.ok) throw await toApiError(response);
  return response.json();
}

export function registerCustomerAccount(input) {
  return postJson('/api/v1/customer-portal/accounts', input);
}

export function activateCustomerAccount(token) {
  return postJson('/api/v1/customer-portal/accounts/activate', { token });
}

export function resendActivationEmail(email) {
  return postJson('/api/v1/customer-portal/accounts/resend-activation', { email });
}

export async function customerLogin(email, password) {
  const payload = await postJson('/api/v1/customer-portal/auth/login', { email, password });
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
