import { apiFetch, apiFetchWithRefresh } from './api.js';
import { toApiError } from './authClient.js';
import { customerFetch, customerFetchWithRefresh } from './customerApi.js';
import { normalizeEsignSession } from './signingHelpers.js';

export const PREVIEW_DIRECTOR_USER_ID = 'preview-director';
export const PREVIEW_CUSTOMER_EMAIL = 'khoi.tran@tancang.vn';

// Adapter API dùng chung cho Ban Giám đốc (TASK-67) và Cổng khách hàng / liên kết ký (TASK-68).
// Khi backend module Signing/ sẵn sàng, chỉ cần khớp đường dẫn tại một nơi duy nhất này.
// linkToken được truyền duy nhất qua header X-Signing-Token để tránh lộ token trong URL/access log.

async function fetchPdfBlobUrl(url, { fetchWithRefresh = null, linkToken = null, signal } = {}) {
  let response;
  if (fetchWithRefresh && !linkToken) {
    response = await fetchWithRefresh(url, { signal }, { Accept: 'application/pdf' });
    if (!response) {
      throw new Error('Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.');
    }
  } else {
    const headers = { Accept: 'application/pdf' };
    if (linkToken) headers['X-Signing-Token'] = linkToken;
    response = await fetch(url, { headers, signal });
  }

  if (!response.ok) {
    throw await toApiError(response);
  }
  const blob = await response.blob();
  return URL.createObjectURL(blob);
}

function createIdempotencyKey() {
  if (typeof globalThis.crypto?.randomUUID === 'function') {
    return globalThis.crypto.randomUUID();
  }
  return `esign-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
}

async function customerOrLinkJson(
  path,
  { linkToken = null, method = 'GET', body, signal, idempotencyKey = null } = {},
) {
  const extraHeaders = idempotencyKey ? { 'Idempotency-Key': idempotencyKey } : {};
  if (linkToken) {
    const headers = {
      Accept: 'application/json',
      'X-Signing-Token': linkToken,
      ...extraHeaders,
    };
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    const response = await fetch(path, {
      method,
      headers,
      body: body !== undefined ? JSON.stringify(body) : undefined,
      signal,
    });
    if (!response.ok) throw await toApiError(response);
    if (response.status === 204) return null;
    return response.json();
  }

  return customerFetch(path, {
    method,
    headers: extraHeaders,
    body: body !== undefined ? JSON.stringify(body) : undefined,
    signal,
  });
}

// --- API nội bộ (Ban Giám đốc / Nhân sự có quyền xem Phiên ký, UC-17) ---

export async function fetchInternalSigningSession(sessionId, options = {}) {
  const raw = await apiFetch(`/api/v1/signing-sessions/${encodeURIComponent(sessionId)}`, options);
  return normalizeEsignSession(raw);
}

export async function fetchInternalSigningPdfBlobUrl(sessionId, { signal } = {}) {
  return fetchPdfBlobUrl(`/api/v1/signing-sessions/${encodeURIComponent(sessionId)}/pdf`, {
    fetchWithRefresh: apiFetchWithRefresh,
    signal,
  });
}

export async function initiateDirectorSign(sessionId, payload, { idempotencyKey } = {}) {
  return apiFetch(`/api/v1/signing-sessions/${encodeURIComponent(sessionId)}/sign`, {
    method: 'POST',
    headers: { 'Idempotency-Key': idempotencyKey || createIdempotencyKey() },
    body: JSON.stringify(payload),
  });
}

export async function declineDirectorSign(sessionId, payload, { idempotencyKey } = {}) {
  return apiFetch(`/api/v1/signing-sessions/${encodeURIComponent(sessionId)}/decline`, {
    method: 'POST',
    headers: { 'Idempotency-Key': idempotencyKey || createIdempotencyKey() },
    body: JSON.stringify(payload),
  });
}

/** Các Phiên ký đang tới Lượt ký của Người dùng đang đăng nhập (UC-17 bước 1). */
export async function fetchPendingSigningSessions() {
  return apiFetch('/api/v1/signing-sessions/pending');
}

export async function fetchDocumentSigningSessions(documentType, documentId) {
  return apiFetch(`/api/v1/signing-sessions?${new URLSearchParams({ documentType, documentId })}`);
}

/** Hủy Phiên ký đang chờ (UC-18): chỉ Người phụ trách, bắt buộc có lý do. */
export async function cancelSigningSession(sessionId, reason) {
  return apiFetch(`/api/v1/signing-sessions/${encodeURIComponent(sessionId)}/cancel`, {
    method: 'POST',
    body: JSON.stringify({ reason }),
  });
}

/** Tạo Phiên ký mới với đúng người ký của phiên trước (UC-18). */
export async function resendSigningSession(sessionId, { idempotencyKey } = {}) {
  return apiFetch(`/api/v1/signing-sessions/${encodeURIComponent(sessionId)}/resend`, {
    method: 'POST',
    headers: { 'Idempotency-Key': idempotencyKey || createIdempotencyKey() },
    body: JSON.stringify({}),
  });
}

// --- API Cổng khách hàng / Liên kết ký an toàn (UC-60, UC-61) ---

export async function fetchCustomerSigningSession(sessionId, { linkToken = null, signal } = {}) {
  const raw = await customerOrLinkJson(
    `/api/v1/customer-portal/signing-sessions/${encodeURIComponent(sessionId)}`,
    { linkToken, signal },
  );
  return normalizeEsignSession(raw);
}

export async function fetchCustomerSigningPdfBlobUrl(sessionId, { linkToken = null, signal } = {}) {
  return fetchPdfBlobUrl(
    `/api/v1/customer-portal/signing-sessions/${encodeURIComponent(sessionId)}/pdf`,
    {
      fetchWithRefresh: linkToken ? null : customerFetchWithRefresh,
      linkToken,
      signal,
    },
  );
}

export async function requestCustomerSigningOtp(sessionId, { linkToken = null } = {}) {
  return customerOrLinkJson(
    `/api/v1/customer-portal/signing-sessions/${encodeURIComponent(sessionId)}/otp`,
    { linkToken, method: 'POST', body: {} },
  );
}

export async function submitCustomerSign(sessionId, payload, { linkToken = null, idempotencyKey } = {}) {
  return customerOrLinkJson(
    `/api/v1/customer-portal/signing-sessions/${encodeURIComponent(sessionId)}/sign`,
    { linkToken, method: 'POST', body: payload, idempotencyKey: idempotencyKey || createIdempotencyKey() },
  );
}

export async function declineCustomerSign(sessionId, payload, { linkToken = null, idempotencyKey } = {}) {
  return customerOrLinkJson(
    `/api/v1/customer-portal/signing-sessions/${encodeURIComponent(sessionId)}/decline`,
    { linkToken, method: 'POST', body: payload, idempotencyKey: idempotencyKey || createIdempotencyKey() },
  );
}

export async function requestCustomerResend(sessionId, payload, { linkToken = null, idempotencyKey } = {}) {
  return customerOrLinkJson(
    `/api/v1/customer-portal/signing-sessions/${encodeURIComponent(sessionId)}/resend-request`,
    { linkToken, method: 'POST', body: payload, idempotencyKey: idempotencyKey || createIdempotencyKey() },
  );
}

// --- Kịch bản dữ liệu mẫu cho route xem trước (/xem-truoc) ---

const SAMPLE_HASH = '7f9c2ba4e88f827d616045507605853ed73b8093f6efbc88eb1a6eacfa66ef26';

function offsetIsoFromNow(days) {
  return new Date(Date.now() + days * 86_400_000).toISOString();
}

export const DEMO_SIGNING_SCENARIOS = Object.freeze([
  {
    key: 'director_ready',
    label: 'Hợp đồng · Chờ Ban Giám đốc ký (Lượt 1)',
    defaultActorMode: 'director',
    session: normalizeEsignSession({
      id: 'demo-director-ready',
      code: 'KS-2026-0011',
      providerTransactionId: 'ESIGN-TX-20260011',
      documentType: 'Contract',
      documentId: 'hd-2026-0005',
      documentCode: 'HD-2026-0005',
      documentName: 'Hợp đồng dịch vụ xếp dỡ & lưu bãi container 2026',
      documentStatus: 'Approved',
      documentVersion: 2,
      customerName: 'Công ty TNHH Tân Cảng Sài Gòn',
      status: 'InProgress',
      pdfFileName: 'HD-2026-0005-v2.pdf',
      pdfHash: SAMPLE_HASH,
      createdAtUtc: offsetIsoFromNow(-1),
      expiresAtUtc: offsetIsoFromNow(7),
      signRounds: [
        {
          id: 'r-1',
          orderNo: 1,
          party: 'Director',
          partyLabel: 'Ban Giám đốc',
          signerUserId: PREVIEW_DIRECTOR_USER_ID,
          signerName: 'Nguyễn Quốc Minh',
          signerTitle: 'Giám đốc Công ty ABC',
          signerEmail: 'quocminh@abc.local',
          status: 'Waiting',
        },
        {
          id: 'r-2',
          orderNo: 2,
          party: 'Customer',
          partyLabel: 'Đại diện Khách hàng',
          signerName: 'Trần Minh Khôi',
          signerTitle: 'Phó Tổng Giám đốc',
          signerEmail: 'khoi.tran@tancang.vn',
          status: 'Pending',
        },
      ],
    }),
  },
  {
    key: 'customer_ready',
    label: 'Hợp đồng · Chờ Khách hàng ký (Lượt 2)',
    defaultActorMode: 'customer',
    session: normalizeEsignSession({
      id: 'demo-customer-ready',
      code: 'KS-2026-0012',
      providerTransactionId: 'ESIGN-TX-20260012',
      documentType: 'Contract',
      documentId: 'hd-2026-0005',
      documentCode: 'HD-2026-0005',
      documentName: 'Hợp đồng dịch vụ xếp dỡ & lưu bãi container 2026',
      documentStatus: 'Approved',
      documentVersion: 2,
      customerName: 'Công ty TNHH Tân Cảng Sài Gòn',
      status: 'InProgress',
      pdfFileName: 'HD-2026-0005-v2.pdf',
      pdfHash: SAMPLE_HASH,
      createdAtUtc: offsetIsoFromNow(-1),
      expiresAtUtc: offsetIsoFromNow(7),
      signRounds: [
        {
          id: 'r-1',
          orderNo: 1,
          party: 'Director',
          partyLabel: 'Ban Giám đốc',
          signerName: 'Nguyễn Quốc Minh',
          signerTitle: 'Giám đốc Công ty ABC',
          signerEmail: 'quocminh@abc.local',
          status: 'Signed',
          signedAtUtc: offsetIsoFromNow(-0.5),
          signatureProviderRef: 'SIG-ABC-881201',
        },
        {
          id: 'r-2',
          orderNo: 2,
          party: 'Customer',
          partyLabel: 'Đại diện Khách hàng',
          signerName: 'Trần Minh Khôi',
          signerTitle: 'Phó Tổng Giám đốc',
          signerEmail: 'khoi.tran@tancang.vn',
          status: 'Waiting',
        },
      ],
    }),
  },
  {
    key: 'payment_sheet_director',
    label: 'Bảng thanh toán · Chờ Ban Giám đốc ký',
    defaultActorMode: 'director',
    session: normalizeEsignSession({
      id: 'demo-payment-sheet',
      code: 'KS-2026-0015',
      providerTransactionId: 'ESIGN-TX-20260015',
      documentType: 'PaymentSheet',
      documentId: 'btt-2026-0003',
      documentCode: 'BTT-2026-0003',
      documentName: 'Bảng thanh toán kỳ tháng 11/2026 — Tuyến Hải Phòng',
      documentStatus: 'Approved',
      documentVersion: 1,
      customerName: 'Công ty Cổ phần Vận tải Hải An',
      status: 'InProgress',
      pdfFileName: 'BTT-2026-0003-v1.pdf',
      pdfHash: '4d20e61c92ab81f47c1322bc7aa904e5e0a817c42d901a3bb015e9d872f1c410',
      createdAtUtc: offsetIsoFromNow(-1),
      expiresAtUtc: offsetIsoFromNow(7),
      signRounds: [
        {
          id: 'r-1',
          orderNo: 1,
          party: 'Director',
          partyLabel: 'Ban Giám đốc',
          signerUserId: PREVIEW_DIRECTOR_USER_ID,
          signerName: 'Nguyễn Quốc Minh',
          signerTitle: 'Giám đốc Công ty ABC',
          signerEmail: 'quocminh@abc.local',
          status: 'Waiting',
        },
        {
          id: 'r-2',
          orderNo: 2,
          party: 'Customer',
          partyLabel: 'Đại diện Khách hàng',
          signerName: 'Lê Hoàng Nam',
          signerTitle: 'Kế toán trưởng',
          signerEmail: 'nam.le@haian.vn',
          status: 'Pending',
        },
      ],
    }),
  },
  {
    key: 'pending_send',
    label: 'Trạng thái Chờ gửi ký (Outbox đang đẩy)',
    defaultActorMode: 'director',
    session: normalizeEsignSession({
      id: 'demo-pending-send',
      code: 'KS-2026-0013',
      documentType: 'Addendum',
      documentId: 'hd-2026-0005-pl01',
      documentCode: 'HD-2026-0005-PL01',
      documentName: 'Phụ lục điều chỉnh đơn giá lưu bãi quý IV',
      documentStatus: 'Approved',
      documentVersion: 1,
      customerName: 'Công ty TNHH Tân Cảng Sài Gòn',
      status: 'PendingSend',
      pdfFileName: 'HD-2026-0005-PL01-v1.pdf',
      pdfHash: '1c7a44e9b2f801c3a508de1b92a117ff63e0914ab812904bc3d77890ef12a655',
      createdAtUtc: '2026-12-09T02:20:00Z',
      signRounds: [
        {
          id: 'r-1',
          orderNo: 1,
          party: 'Director',
          partyLabel: 'Ban Giám đốc',
          signerName: 'Nguyễn Quốc Minh',
          signerEmail: 'quocminh@abc.local',
          status: 'Pending',
        },
        {
          id: 'r-2',
          orderNo: 2,
          party: 'Customer',
          partyLabel: 'Đại diện Khách hàng',
          signerName: 'Trần Minh Khôi',
          signerEmail: 'khoi.tran@tancang.vn',
          status: 'Pending',
        },
      ],
    }),
  },
  {
    key: 'completed',
    label: 'Trạng thái Ký thành công (Đủ 2 lượt)',
    defaultActorMode: 'director',
    session: normalizeEsignSession({
      id: 'demo-completed',
      code: 'KS-2026-0009',
      providerTransactionId: 'ESIGN-TX-20260009',
      documentType: 'Contract',
      documentId: 'hd-2026-0006',
      documentCode: 'HD-2026-0006',
      documentName: 'Hợp đồng vận chuyển hàng rời nội địa',
      documentStatus: 'Active',
      documentVersion: 1,
      customerName: 'Công ty Cổ phần Vận tải Hải An',
      status: 'Completed',
      pdfFileName: 'HD-2026-0006-v1-signed.pdf',
      pdfHash: '91b4c802e55704a7d1e6c90f28371c4a82e105f7d99c03b21a6e4480b7f13d09',
      createdAtUtc: '2026-12-07T03:00:00Z',
      completedAtUtc: '2026-12-07T09:42:00Z',
      signRounds: [
        {
          id: 'r-1',
          orderNo: 1,
          party: 'Director',
          partyLabel: 'Ban Giám đốc',
          signerName: 'Nguyễn Quốc Minh',
          signerEmail: 'quocminh@abc.local',
          status: 'Signed',
          signedAtUtc: '2026-12-07T04:15:00Z',
          signatureProviderRef: 'SIG-ABC-774011',
        },
        {
          id: 'r-2',
          orderNo: 2,
          party: 'Customer',
          partyLabel: 'Đại diện Khách hàng',
          signerName: 'Lê Hoàng Nam',
          signerEmail: 'nam.le@haian.vn',
          status: 'Signed',
          signedAtUtc: '2026-12-07T09:42:00Z',
          signatureProviderRef: 'SIG-CUS-774098',
        },
      ],
    }),
  },
  {
    key: 'failed',
    label: 'Trạng thái Ký thất bại (Hết hạn / Lỗi dịch vụ)',
    defaultActorMode: 'customer',
    session: normalizeEsignSession({
      id: 'demo-failed',
      code: 'KS-2026-0008',
      providerTransactionId: 'ESIGN-TX-20260008',
      documentType: 'Contract',
      documentId: 'hd-2026-0005',
      documentCode: 'HD-2026-0005',
      documentName: 'Hợp đồng dịch vụ xếp dỡ & lưu bãi container 2026',
      documentStatus: 'Approved',
      documentVersion: 1,
      customerName: 'Công ty TNHH Tân Cảng Sài Gòn',
      status: 'Failed',
      failureReason: 'Phiên ký quá hạn xác thực OTP từ Dịch vụ ký điện tử.',
      pdfFileName: 'HD-2026-0005-v1.pdf',
      pdfHash: '551d930a82f4e110c3298b66f0e491a7781c309b2d45a710f92c8841ea034d22',
      createdAtUtc: offsetIsoFromNow(-8),
      expiresAtUtc: offsetIsoFromNow(-2),
      signRounds: [
        {
          id: 'r-1',
          orderNo: 1,
          party: 'Director',
          partyLabel: 'Ban Giám đốc',
          signerName: 'Nguyễn Quốc Minh',
          signerEmail: 'quocminh@abc.local',
          status: 'Signed',
          signedAtUtc: offsetIsoFromNow(-7),
        },
        {
          id: 'r-2',
          orderNo: 2,
          party: 'Customer',
          partyLabel: 'Đại diện Khách hàng',
          signerName: 'Trần Minh Khôi',
          signerEmail: 'khoi.tran@tancang.vn',
          status: 'Failed',
          reason: 'Quá hạn xác thực chữ ký.',
        },
      ],
    }),
  },
  {
    key: 'cancelled',
    label: 'Trạng thái Hủy ký (Đã từ chối / Hủy phiên)',
    defaultActorMode: 'director',
    session: normalizeEsignSession({
      id: 'demo-cancelled',
      code: 'KS-2026-0007',
      providerTransactionId: 'ESIGN-TX-20260007',
      documentType: 'Addendum',
      documentId: 'hd-2026-0005-pl01',
      documentCode: 'HD-2026-0005-PL01',
      documentName: 'Phụ lục điều chỉnh đơn giá lưu bãi quý IV',
      documentStatus: 'Approved',
      documentVersion: 1,
      customerName: 'Công ty TNHH Tân Cảng Sài Gòn',
      status: 'Cancelled',
      failureReason: 'Cập nhật lại email người đại diện ủy quyền phía Khách hàng.',
      pdfFileName: 'HD-2026-0005-PL01-v1.pdf',
      pdfHash: '2290af6c18b47301e5502c941ab87f0039d712e8c09451ab6d70981f332c9b41',
      createdAtUtc: '2026-12-02T01:00:00Z',
      signRounds: [
        {
          id: 'r-1',
          orderNo: 1,
          party: 'Director',
          partyLabel: 'Ban Giám đốc',
          signerName: 'Nguyễn Quốc Minh',
          signerEmail: 'quocminh@abc.local',
          status: 'Cancelled',
          reason: 'Người phụ trách hủy phiên để đổi thông tin người ký.',
        },
        {
          id: 'r-2',
          orderNo: 2,
          party: 'Customer',
          partyLabel: 'Đại diện Khách hàng',
          signerName: 'Trần Minh Khôi',
          signerEmail: 'khoi.tran@tancang.vn',
          status: 'Cancelled',
        },
      ],
    }),
  },
]);

export function getDemoScenarioByKey(key) {
  return DEMO_SIGNING_SCENARIOS.find((item) => item.key === key) ?? DEMO_SIGNING_SCENARIOS[0];
}
