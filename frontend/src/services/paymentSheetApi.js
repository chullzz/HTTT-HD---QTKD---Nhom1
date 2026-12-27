import { apiDownload, apiFetch } from './api';

export const listPaymentSheets = () => apiFetch('/api/v1/payment-sheets');

export const getPaymentSheet = (id) => apiFetch(`/api/v1/payment-sheets/${id}`);

export const getPaymentSheetLookups = () => apiFetch('/api/v1/payment-sheets/lookups');

export const submitPaymentSheet = (id) =>
  apiFetch(`/api/v1/payment-sheets/${id}/submit`, { method: 'POST' });

export const publishPaymentSheet = (id, dueDate) =>
  apiFetch(`/api/v1/payment-sheets/${id}/publish`, {
    method: 'POST',
    body: JSON.stringify({ dueDate }),
  });

export const downloadSignedPaymentSheetPdf = (sheet) =>
  apiDownload(`/api/v1/payment-sheets/${sheet.id}/signed-pdf`, `${sheet.code}-da-ky-dien-tu.pdf`);

export const previewPaymentSheet = (payload) =>
  apiFetch('/api/v1/payment-sheets/preview', {
    method: 'POST',
    body: JSON.stringify(payload),
  });

export const createPaymentSheet = (payload, idempotencyKey) =>
  apiFetch('/api/v1/payment-sheets', {
    method: 'POST',
    headers: {
      'Idempotency-Key': idempotencyKey,
    },
    body: JSON.stringify(payload),
  });

export const previewPaymentSheetAdjustment = (id, adjustmentKind) =>
  apiFetch(`/api/v1/payment-sheets/${id}/adjustments/preview`, {
    method: 'POST',
    body: JSON.stringify({ adjustmentKind }),
  });

export const createPaymentSheetAdjustment = (id, payload, idempotencyKey) =>
  apiFetch(`/api/v1/payment-sheets/${id}/adjustments`, {
    method: 'POST',
    headers: {
      'Idempotency-Key': idempotencyKey,
    },
    body: JSON.stringify(payload),
  });

export const editPaymentSheet = (id, payload) =>
  apiFetch(`/api/v1/payment-sheets/${id}`, {
    method: 'PUT',
    body: JSON.stringify(payload),
  });

export const exportPaymentSheet = (id, format) =>
  apiDownload(`/api/v1/payment-sheets/${id}/export?format=${encodeURIComponent(format)}`);

export const downloadCustomerFeedbackAttachment = (sheetId, attachment) =>
  apiDownload(`/api/v1/payment-sheets/${sheetId}/customer-feedback-attachments/${attachment.id}`, attachment.fileName);

export const sendPaymentSheetReconciliation = (id, payload) =>
  apiFetch(`/api/v1/payment-sheets/${id}/send-reconciliation`, {
    method: 'POST',
    body: JSON.stringify(payload),
  });

export const reconcilePaymentSheetManual = (id, formData) =>
  apiFetch(`/api/v1/payment-sheets/${id}/reconcile-manual`, {
    method: 'POST',
    body: formData,
  });
