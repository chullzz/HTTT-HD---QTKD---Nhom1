import { randomUUID } from 'node:crypto';
import { expect } from '@playwright/test';

export const password = 'Admin@123';

/** Gọi API thật, không kiểm mã HTTP. Mỗi lần gọi có một Idempotency-Key riêng, trừ khi truyền `key` để thử gửi trùng. */
export async function send(request, method, path, { token, key = randomUUID(), ...options } = {}) {
  const headers = { 'Idempotency-Key': key };
  if (token) headers.Authorization = `Bearer ${token}`;
  const response = await request.fetch(`/api/v1${path}`, { method, headers, ...options });
  const body = await response.text();
  return { status: response.status(), body: body ? JSON.parse(body) : undefined };
}

/** Gọi API thật và kiểm tra mã HTTP mong đợi. */
export async function call(request, method, path, status, options) {
  const response = await send(request, method, path, options);
  expect(response.status, `${method} ${path}`).toBe(status);
  return response.body;
}

/** Tài khoản Cổng khách hàng; trả access token. */
export async function portalLogin(request, email, portalPassword) {
  return (await call(request, 'POST', '/customer-portal/auth/login', 200, { data: { email, password: portalPassword } })).accessToken;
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
