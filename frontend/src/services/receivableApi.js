import { apiFetch } from './api';

/** Bộ lọc { customerId, status, dueFrom, dueTo }, ngày dạng yyyy-MM-dd; giá trị trống thì bỏ qua. */
export function listReceivables(filters) {
  const query = new URLSearchParams(Object.entries(filters).filter(([, value]) => value)).toString();
  return apiFetch(`/api/v1/receivables${query ? `?${query}` : ''}`);
}

export const getReceivable = (id) => apiFetch(`/api/v1/receivables/${encodeURIComponent(id)}`);
