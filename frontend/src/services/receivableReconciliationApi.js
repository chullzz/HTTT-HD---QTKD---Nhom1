import { apiFetch, apiFetchWithRefresh } from './api.js';
import { toApiError } from './authClient.js';

export function listReceivableReconciliations({ status = '', customerId = '', requestCode = '' } = {}, options) {
  const params = new URLSearchParams();
  if (status) params.set('status', status);
  if (customerId) params.set('customerId', customerId);
  if (requestCode) params.set('requestCode', requestCode.trim());
  const query = params.toString();
  return apiFetch(`/api/v1/receivable-reconciliations${query ? `?${query}` : ''}`, options);
}

export function getReceivableReconciliationDetail(id, options) {
  return apiFetch(`/api/v1/receivable-reconciliations/${encodeURIComponent(id)}`, options);
}

export function respondReceivableReconciliation(id, formData) {
  return apiFetch(`/api/v1/receivable-reconciliations/${encodeURIComponent(id)}/respond`, {
    method: 'POST',
    body: formData,
  });
}

export async function downloadReceivableReconciliationAttachment(id, attachmentId) {
  const response = await apiFetchWithRefresh(
    `/api/v1/receivable-reconciliations/${encodeURIComponent(id)}/attachments/${encodeURIComponent(attachmentId)}`,
    { method: 'GET' }
  );
  if (!response) return null;
  if (!response.ok) {
    throw await toApiError(response, 'Không tải được tệp chứng từ.');
  }
  const blob = await response.blob();
  const contentType = response.headers.get('Content-Type') || blob.type || 'application/octet-stream';
  return { blob, contentType };
}
