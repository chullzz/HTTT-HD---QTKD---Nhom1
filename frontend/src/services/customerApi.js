// Cổng khách hàng (TASK-24.1, PB-07): phiên đăng nhập của Tài khoản khách hàng tách khỏi phiên
// nhân viên nội bộ (services/api.js). Email có thể trùng giữa hai bảng nên hai phiên không dùng chung.
import { createAuthClient, toApiError } from './authClient.js';
import {
  buildPaymentSheetQuery,
  buildProductionPeriodQuery,
} from './customerPortalBilling.js';
import {
  buildCustomerReceivablesQuery,
  buildReceivableDetailQuery,
  buildReconciliationRequestsQuery,
} from './customerPortalReceivables.js';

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

export function createIdempotencyKey() {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return `idem-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
}

export function getCustomerPendingDocuments(
  { documentType = '', actionType = '' } = {},
  options
) {
  const params = new URLSearchParams();
  if (documentType) params.set('documentType', documentType);
  if (actionType) params.set('actionType', actionType);
  const query = params.toString();
  return customerFetch(`/api/v1/customer-portal/pending-documents${query ? `?${query}` : ''}`, options);
}

export function getCustomerPendingDocumentDetail(documentType, id, options) {
  return customerFetch(
    `/api/v1/customer-portal/pending-documents/${encodeURIComponent(documentType)}/${encodeURIComponent(id)}`,
    options
  );
}

export function confirmCustomerPendingDocument(documentType, id, body, idempotencyKey) {
  return customerFetch(
    `/api/v1/customer-portal/pending-documents/${encodeURIComponent(documentType)}/${encodeURIComponent(id)}/confirm`,
    {
      method: 'POST',
      headers: { 'Idempotency-Key': idempotencyKey },
      body: JSON.stringify(body),
    }
  );
}

export function submitCustomerDocumentFeedback(documentType, id, formData, idempotencyKey) {
  return customerFetch(
    `/api/v1/customer-portal/pending-documents/${encodeURIComponent(documentType)}/${encodeURIComponent(id)}/feedback`,
    {
      method: 'POST',
      headers: { 'Idempotency-Key': idempotencyKey },
      body: formData,
    }
  );
}

export function getCustomerFeedbacks(
  { documentType = '', documentId = '', status = '' } = {},
  options
) {
  const params = new URLSearchParams();
  if (documentType) params.set('documentType', documentType);
  if (documentId) params.set('documentId', documentId);
  if (status) params.set('status', status);
  const query = params.toString();
  return customerFetch(`/api/v1/customer-portal/feedbacks${query ? `?${query}` : ''}`, options);
}

async function fetchCustomerBlob(path) {
  const response = await customerClient.fetchWithRefresh(path, { method: 'GET' });
  if (!response) return null;
  if (!response.ok) {
    throw await toApiError(response, 'Không tải được tệp đính kèm.');
  }
  const blob = await response.blob();
  const contentType = response.headers.get('Content-Type') || blob.type || 'application/octet-stream';
  return { blob, contentType };
}

export function downloadCustomerPendingAttachment(documentType, id, attachmentId) {
  return fetchCustomerBlob(
    `/api/v1/customer-portal/pending-documents/${encodeURIComponent(documentType)}/${encodeURIComponent(id)}/attachments/${encodeURIComponent(attachmentId)}`
  );
}

export function downloadCustomerFeedbackAttachment(requestId, attachmentId) {
  return fetchCustomerBlob(
    `/api/v1/customer-portal/feedbacks/${encodeURIComponent(requestId)}/attachments/${encodeURIComponent(attachmentId)}`
  );
}

export function getCustomerContracts({ q = '', status = '' } = {}, options) {
  const params = new URLSearchParams();
  if (q) params.set('q', q);
  if (status) params.set('status', status);
  const query = params.toString();
  return customerFetch(`/api/v1/customer-portal/contracts${query ? `?${query}` : ''}`, options);
}

export function getCustomerContractDetail(id, options) {
  return customerFetch(`/api/v1/customer-portal/contracts/${encodeURIComponent(id)}`, options);
}

export function downloadCustomerContractAttachment(id, attachmentId) {
  return fetchCustomerBlob(
    `/api/v1/customer-portal/contracts/${encodeURIComponent(id)}/attachments/${encodeURIComponent(attachmentId)}`
  );
}

export function submitCustomerContractChangeRequest(id, payload, idempotencyKey) {
  return customerFetch(`/api/v1/customer-portal/contracts/${encodeURIComponent(id)}/change-requests`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      ...(idempotencyKey ? { 'Idempotency-Key': idempotencyKey } : {}),
    },
    body: JSON.stringify(payload),
  });
}

export function getCustomerContractChangeRequests(contractId = '', options) {
  const params = new URLSearchParams();
  if (contractId) params.set('contractId', contractId);
  const query = params.toString();
  return customerFetch(`/api/v1/customer-portal/change-requests${query ? `?${query}` : ''}`, options);
}

export function getCustomerProductionPeriods(filters = {}, options) {
  const query = buildProductionPeriodQuery(filters);
  return customerFetch(`/api/v1/customer-portal/production-periods${query ? `?${query}` : ''}`, options);
}

export function getCustomerProductionPeriodDetail(periodId, { serviceId = '' } = {}, options) {
  const params = new URLSearchParams();
  if (serviceId) params.set('serviceId', serviceId);
  const query = params.toString();
  return customerFetch(
    `/api/v1/customer-portal/production-periods/${encodeURIComponent(periodId)}${query ? `?${query}` : ''}`,
    options
  );
}

export function downloadCustomerProductionVolumeAttachment(periodId, volumeId, attachmentId) {
  return fetchCustomerBlob(
    `/api/v1/customer-portal/production-periods/${encodeURIComponent(periodId)}/volumes/${encodeURIComponent(volumeId)}/attachments/${encodeURIComponent(attachmentId)}`
  );
}

export function downloadCustomerProductionStatement(periodId, { attachmentId = '', format = '' } = {}) {
  const params = new URLSearchParams();
  if (attachmentId) params.set('attachmentId', attachmentId);
  if (format) params.set('format', format);
  const query = params.toString();
  return fetchCustomerBlob(
    `/api/v1/customer-portal/production-periods/${encodeURIComponent(periodId)}/statement${query ? `?${query}` : ''}`
  );
}

export function getCustomerPaymentSheets(filters = {}, options) {
  const query = buildPaymentSheetQuery(filters);
  return customerFetch(`/api/v1/customer-portal/payment-sheets${query ? `?${query}` : ''}`, options);
}

export function getCustomerPaymentSheetDetail(id, options) {
  return customerFetch(`/api/v1/customer-portal/payment-sheets/${encodeURIComponent(id)}`, options);
}

export function downloadCustomerPaymentSheetAttachment(id, attachmentId) {
  return fetchCustomerBlob(
    `/api/v1/customer-portal/payment-sheets/${encodeURIComponent(id)}/attachments/${encodeURIComponent(attachmentId)}`
  );
}

export function getCustomerReceivables(filters = {}, options) {
  const query = buildCustomerReceivablesQuery(filters);
  return customerFetch(`/api/v1/customer-portal/receivables${query ? `?${query}` : ''}`, options);
}

export function getCustomerReceivableDetail(id, filters = {}, options) {
  const query = buildReceivableDetailQuery(filters);
  return customerFetch(
    `/api/v1/customer-portal/receivables/${encodeURIComponent(id)}${query ? `?${query}` : ''}`,
    options
  );
}

export function downloadCustomerReceivablePaymentAttachment(receivableId, paymentKey, attachmentId) {
  return fetchCustomerBlob(
    `/api/v1/customer-portal/receivables/${encodeURIComponent(receivableId)}/payments/${encodeURIComponent(paymentKey)}/attachments/${encodeURIComponent(attachmentId)}`
  );
}

export function submitCustomerReceivableReconciliation(formData, idempotencyKey) {
  return customerFetch('/api/v1/customer-portal/receivables/reconciliation-requests', {
    method: 'POST',
    headers: { 'Idempotency-Key': idempotencyKey },
    body: formData,
  });
}

export function getCustomerReceivableReconciliations(filters = {}, options) {
  const query = buildReconciliationRequestsQuery(filters);
  return customerFetch(
    `/api/v1/customer-portal/receivables/reconciliation-requests${query ? `?${query}` : ''}`,
    options
  );
}

export function getCustomerReceivableReconciliationDetail(requestId, options) {
  return customerFetch(
    `/api/v1/customer-portal/receivables/reconciliation-requests/${encodeURIComponent(requestId)}`,
    options
  );
}

export function addCustomerReceivableReconciliationMessage(requestId, formData, idempotencyKey) {
  return customerFetch(
    `/api/v1/customer-portal/receivables/reconciliation-requests/${encodeURIComponent(requestId)}/messages`,
    {
      method: 'POST',
      headers: { 'Idempotency-Key': idempotencyKey },
      body: formData,
    }
  );
}

export function downloadCustomerReconciliationAttachment(requestId, attachmentId) {
  return fetchCustomerBlob(
    `/api/v1/customer-portal/receivables/reconciliation-requests/${encodeURIComponent(requestId)}/attachments/${encodeURIComponent(attachmentId)}`
  );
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
