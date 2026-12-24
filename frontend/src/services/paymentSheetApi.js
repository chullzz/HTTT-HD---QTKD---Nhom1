import { apiFetch } from './api';

export const listPaymentSheets = () => apiFetch('/api/v1/payment-sheets');

export const getPaymentSheet = (id) => apiFetch(`/api/v1/payment-sheets/${id}`);

export const getPaymentSheetLookups = () => apiFetch('/api/v1/payment-sheets/lookups');

export const submitPaymentSheet = (id) =>
  apiFetch(`/api/v1/payment-sheets/${id}/submit`, { method: 'POST' });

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
