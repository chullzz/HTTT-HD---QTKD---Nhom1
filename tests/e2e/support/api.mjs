import { randomUUID } from 'node:crypto';
import { expect } from '@playwright/test';

export const password = 'Admin@123';

/** Gọi API thật và kiểm tra mã HTTP mong đợi. Mỗi lần gọi có một Idempotency-Key riêng. */
export async function call(request, method, path, status, { token, ...options } = {}) {
  const headers = { 'Idempotency-Key': randomUUID() };
  if (token) headers.Authorization = `Bearer ${token}`;
  const response = await request.fetch(`/api/v1${path}`, { method, headers, ...options });
  expect(response.status(), `${method} ${path}`).toBe(status);
  const body = await response.text();
  return body ? JSON.parse(body) : undefined;
}

export async function login(request, usernameOrEmail) {
  return (await call(request, 'POST', '/auth/login', 200, { data: { usernameOrEmail, password } })).accessToken;
}

/** Hồ sơ trong danh sách chờ duyệt của một Người dùng; undefined nếu Người dùng không thấy Hồ sơ đó. */
export async function findPending(request, token, documentId) {
  const pending = await call(request, 'GET', '/approvals/pending', 200, { token });
  return pending.find((entry) => entry.documentId === documentId);
}

export async function decide(request, token, documentId, decision, reason) {
  const item = await findPending(request, token, documentId);
  expect(item, `Pending approval for ${documentId}`).toBeDefined();
  await call(request, 'POST', `/approvals/${item.instanceId}/decision`, 204, {
    token, data: { decision, reason },
  });
}
