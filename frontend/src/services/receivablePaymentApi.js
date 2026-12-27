import { apiDownload, apiFetch } from './api';

const paymentsPath = (receivableId) => `/api/v1/receivables/${encodeURIComponent(receivableId)}/payments`;

/** payment: { amount, paidAt, method, documentNumber, note }; amount là chuỗi thập phân, paidAt dạng yyyy-MM-dd. */
export function recordReceivablePayment(receivableId, payment, files, idempotencyKey) {
  const body = new FormData();
  Object.entries(payment).forEach(([name, value]) => body.append(name, value));
  files.forEach((file) => body.append('files', file));
  return apiFetch(paymentsPath(receivableId), {
    method: 'POST',
    body,
    headers: { 'Idempotency-Key': idempotencyKey },
  });
}

export const downloadReceivablePaymentAttachment = (receivableId, attachment) =>
  apiDownload(`${paymentsPath(receivableId)}/attachments/${encodeURIComponent(attachment.id)}`, attachment.fileName);
