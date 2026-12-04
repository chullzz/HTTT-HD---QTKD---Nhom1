import { randomInt, randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { test, expect } from '@playwright/test';

const password = 'Admin@123';
const portalPassword = 'Khach@123';
const contractPdf = readFileSync(new URL('../fixtures/contract.pdf', import.meta.url));

async function call(request, method, path, status, { token, ...options } = {}) {
  const headers = { 'Idempotency-Key': randomUUID() };
  if (token) headers.Authorization = `Bearer ${token}`;
  const response = await request.fetch(`/api/v1${path}`, { method, headers, ...options });
  expect(response.status(), `${method} ${path}`).toBe(status);
  const body = await response.text();
  return body ? JSON.parse(body) : undefined;
}

async function login(request, usernameOrEmail) {
  return (await call(request, 'POST', '/auth/login', 200, { data: { usernameOrEmail, password } })).accessToken;
}

async function decide(request, token, documentId, decision, reason) {
  const pending = await call(request, 'GET', '/approvals/pending', 200, { token });
  const item = pending.find((entry) => entry.documentId === documentId);
  expect(item, `Pending approval for ${documentId}`).toBeDefined();
  await call(request, 'POST', `/approvals/${item.instanceId}/decision`, 204, {
    token, data: { decision, reason },
  });
}

test('Sprint 2: service registration, role access, contract revision, price approval and audit trail', async ({ page, request, browser }, testInfo) => {
  const taxCode = String(randomInt(1_000_000_000, 10_000_000_000));
  const companyName = `Công ty Demo Sprint 2 ${taxCode}`;
  const email = `task43-${taxCode}@example.com`;
  const from = new Date().toISOString();
  const startDate = new Date(Date.now() - 86_400_000).toISOString().slice(0, 10);
  const endDate = `${new Date().getUTCFullYear() + 1}-12-31`;
  const priceEndDate = new Date(Date.now() + 7 * 86_400_000).toISOString().slice(0, 10);
  const [admin, legal, director] = await Promise.all(['admin', 'quocminh', 'duchung'].map((user) => login(request, user)));

  const registration = await test.step('PB-52: submit the public form', async () => {
    await page.goto('/dang-ky-dich-vu');
    for (const [field, value] of Object.entries({
      taxCode, companyName, address: '45 Trần Phú', representative: 'Nguyễn An',
      contactName: 'Nguyễn An', contactPhone: '0912345678', contactEmail: email, serviceNeeds: 'Bốc xếp container',
    })) {
      await page.locator(`[name="${field}"]`).fill(value);
    }
    const response = page.waitForResponse((res) => res.url().endsWith('/api/v1/service-registrations') && res.request().method() === 'POST');
    await page.getByRole('button', { name: 'Gửi yêu cầu đăng ký' }).click();
    const submitted = await response;
    expect(submitted.status()).toBe(201);
    const result = await submitted.json();
    await expect(page.getByText('Đã tiếp nhận yêu cầu đăng ký', { exact: true })).toBeVisible();
    await expect(page.getByText(`Mã yêu cầu của bạn là ${result.requestCode}`, { exact: false })).toBeVisible();
    return result;
  });

  const sales = await test.step('PB-07, PB-09: sign in as Sales and check role restrictions', async () => {
    await page.goto('/');
    await page.getByPlaceholder('admin hoặc minhanh@abc.local').fill('minhanh');
    await page.locator('input[type=password]').fill(password);
    const response = page.waitForResponse((res) => res.url().endsWith('/api/v1/auth/login') && res.request().method() === 'POST');
    await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click();
    const signedIn = await response;
    expect(signedIn.status()).toBe(200);
    const { accessToken } = await signedIn.json();
    await expect(page).toHaveURL(/\/khach-hang$/);
    await expect(page.getByText('Vai trò và phân quyền', { exact: true })).toHaveCount(0);
    await page.goto('/vai-tro-phan-quyen');
    await expect(page.getByText('Bạn không có quyền truy cập chức năng này')).toBeVisible();
    await call(request, 'GET', '/roles', 403, { token: accessToken });
    await call(request, 'GET', '/roles', 200, { token: admin });
    const role = await call(request, 'POST', '/roles', 201, {
      token: admin, data: { code: `T43_${taxCode}`, name: `E2E role ${taxCode}`, permissionCodes: ['Customer.View'] },
    });
    const options = await call(request, 'GET', '/users/options', 200, { token: admin });
    const username = `t43_${taxCode}`;
    const staff = await call(request, 'POST', '/users', 201, {
      token: admin, data: { fullName: 'E2E restricted employee', email: `${username}@example.com`, username,
        departmentId: options.departments[0].id, roleId: role.id },
    });
    const reset = await call(request, 'POST', `/users/${staff.id}/reset-password`, 200, { token: admin });
    const temporary = await call(request, 'POST', '/auth/login', 200, {
      data: { usernameOrEmail: username, password: reset.temporaryPassword },
    });
    await call(request, 'POST', '/auth/change-password', 200, {
      token: temporary.accessToken, data: { currentPassword: reset.temporaryPassword, newPassword: password, confirmPassword: password },
    });
    for (const employee of ['duchung', 'thuhuong', username]) {
      const context = await browser.newContext({ baseURL: new URL(page.url()).origin });
      try {
        const staffPage = await context.newPage();
        await staffPage.goto('/');
        await staffPage.getByPlaceholder('admin hoặc minhanh@abc.local').fill(employee);
        await staffPage.locator('input[type=password]').fill(password);
        await staffPage.getByRole('button', { name: 'Đăng nhập', exact: true }).click();
        await expect(staffPage.getByPlaceholder('admin hoặc minhanh@abc.local')).toHaveCount(0);
        await expect(staffPage.getByRole('link', { name: 'Vai trò và phân quyền', exact: true })).toHaveCount(0);
        await staffPage.goto('/vai-tro-phan-quyen');
        await expect(staffPage.getByText('Bạn không có quyền truy cập chức năng này')).toBeVisible();
      } finally { await context.close(); }
    }
    return accessToken;
  });

  const customer = await test.step('PB-52, PB-07: Sales receives the request and the customer activates their portal account', async () => {
    const inquiry = await call(request, 'GET', `/service-registrations/${registration.id}`, 200, { token: sales });
    expect(inquiry).toMatchObject({ requestCode: registration.requestCode, companyName, taxCode });
    const created = await call(request, 'POST', '/customers', 201, {
      token: sales,
      data: { name: companyName, taxCode, address: inquiry.address, representative: inquiry.representative,
        contactPerson: inquiry.contactName, phone: inquiry.contactPhone, email: inquiry.contactEmail },
    });
    const account = await call(request, 'POST', '/customer-portal/accounts', 201, {
      data: { email, password: portalPassword, confirmPassword: portalPassword, companyName, taxCode,
        phone: inquiry.contactPhone, contactName: inquiry.contactName },
    });
    const token = new URL(account.activationUrl).searchParams.get('token');
    await call(request, 'POST', '/customer-portal/accounts/activate', 200, { data: { token } });
    return created;
  });

  const contract = await test.step('PB-17: edit a draft and a returned contract, then verify the approved contract is locked', async () => {
    const content = { name: `Hợp đồng ${taxCode}`, startDate, endDate, value: '2400000000', currency: 'VND',
      paymentTerms: 'Thanh toán trong 30 ngày', serviceTerms: 'Bốc xếp container' };
    const created = await call(request, 'POST', '/contracts', 201, {
      token: sales, multipart: { ...content, customerId: customer.id,
        files: { name: 'contract.pdf', mimeType: 'application/pdf', buffer: contractPdf } },
    });
    const path = `/contracts/${created.id}`;
    const draft = await call(request, 'PUT', path, 200, {
      token: sales, multipart: { ...content, version: created.version, paymentTerms: 'Thanh toán trong 45 ngày' },
    });
    expect(draft).toMatchObject({ status: 'Draft', paymentTerms: 'Thanh toán trong 45 ngày' });
    await call(request, 'POST', `${path}/submit`, 200, { token: sales });
    const note = 'Bổ sung điều khoản chậm thanh toán';
    await decide(request, legal, created.id, 'RequestRevision', note);
    const returned = await call(request, 'GET', path, 200, { token: sales });
    expect(returned.status).toBe('RevisionRequested');
    await page.goto(`/hop-dong/${created.id}`);
    await page.getByRole('button', { name: 'Chỉnh sửa', exact: true }).click();
    // Nhãn của ô này chưa gắn với ô nhập (không có htmlFor), nên chọn ô nhập đứng ngay sau nhãn.
    await page.getByText('Điều khoản thanh toán *', { exact: true }).locator('xpath=following::textarea[1]').fill(note);
    const revisionResponse = page.waitForResponse(res => res.url().endsWith(`/api/v1/contracts/${created.id}`) && res.request().method() === 'PUT');
    await page.getByRole('button', { name: 'Lưu', exact: true }).click();
    const revision = await revisionResponse;
    expect(revision.status()).toBe(200);
    const revised = await revision.json();
    expect(revised.paymentTerms).toBe(note);
    await call(request, 'POST', `${path}/submit`, 200, { token: sales });
    await decide(request, legal, created.id, 'Approve');
    await decide(request, director, created.id, 'Approve');
    const approved = await call(request, 'GET', path, 200, { token: sales });
    expect(approved).toMatchObject({ status: 'Approved', paymentTerms: note });
    const conflict = await call(request, 'PUT', path, 409, {
      token: sales, multipart: { ...content, version: approved.version },
    });
    expect(conflict.detail).toMatch(/phụ lục/i);
    return approved;
  });

  const price = await test.step('PB-31, PB-34: create a contract price list and obtain approval from the Director', async () => {
    const services = await call(request, 'GET', '/services', 200, { token: admin });
    const handling = services.find((item) => item.code === 'BX-CONT');
    expect(handling, 'Run docs/testing/sprint-2/demo-data.mjs once against the E2E database').toBeDefined();
    const created = await call(request, 'POST', '/pricelists', 201, {
      token: sales, multipart: { customerId: customer.id, contractId: contract.id, startDate, endDate: priceEndDate,
        'lines[0].serviceId': handling.id, 'lines[0].unitPrice': '1450000' },
    });
    expect(created.status).toBe('Draft');
    const path = `/pricelists/${created.id}`;
    await call(request, 'POST', `${path}/submit`, 200, { token: sales });
    await decide(request, director, created.id, 'Approve');
    expect(await call(request, 'GET', path, 200, { token: sales })).toMatchObject({ status: 'Approved' });
    await call(request, 'POST', `${path}/activate`, 200, { token: sales });
    expect(await call(request, 'GET', path, 200, { token: sales })).toMatchObject({ status: 'Active' });
    return created;
  });

  await test.step('PB-58: sign in to the portal and see the approved price list for this customer', async () => {
    await page.goto('/cong-khach-hang/bang-gia');
    await page.getByPlaceholder('doanh-nghiep@example.com').fill(email);
    await page.locator('input[type=password]').fill(portalPassword);
    const response = page.waitForResponse((res) => new URL(res.url()).pathname === '/api/v1/customer-portal/price-lists');
    await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click();
    const priceLists = await response;
    expect(priceLists.status()).toBe(200);
    expect(await priceLists.json()).toEqual([expect.objectContaining({ id: price.id, isCurrent: true })]);
    await expect(page).toHaveURL(/\/cong-khach-hang\/bang-gia$/);
    await expect(page.getByText(price.code, { exact: true })).toBeVisible();
  });

  await test.step('PB-13, PB-49: find approval records with actor, timestamp and status changes', async () => {
    const auditor = await call(request, 'GET', '/audit-logs/metadata', 200, { token: admin });
    const approver = auditor.users.find((user) => user.username === 'duchung');
    expect(approver).toBeDefined();
    for (const [entityType, entityId] of [['Contract', contract.id], ['PriceList', price.id]]) {
      const results = await call(request, 'GET', '/audit-logs', 200, {
        token: admin, params: { fromDate: from, userId: approver.id, entityType, action: 'Approve', pageSize: 100 },
      });
      expect(results.items).toEqual(expect.arrayContaining([
        expect.objectContaining({ entityId, userId: approver.id, createdAt: expect.any(String), statusAfter: 'Approved' }),
      ]));
    }
    const edits = await call(request, 'GET', '/audit-logs', 200, {
      token: admin, params: { fromDate: from, entityType: 'Contract', action: 'UpdateContract', entityCode: contract.code, pageSize: 100 },
    });
    expect(edits.items.filter(log => log.entityId === contract.id)).toHaveLength(2);
    for (const log of edits.items.filter(item => item.entityId === contract.id)) {
      const detail = await call(request, 'GET', `/audit-logs/${log.id}`, 200, { token: admin });
      expect(detail.userId).toBe(contract.owner.id);
      const changes = JSON.parse(detail.changesJson);
      expect(changes.before.paymentTerms).toBeDefined();
      expect(changes.after.paymentTerms).toBeDefined();
    }
  });

  await test.step('Contract scope, expiry warning and renewal through the Sales interface', async () => {
    await page.goto('/bang-gia');
    const alerts = page.getByRole('region', { name: 'Thông báo Bảng giá hết hạn' });
    const alert = alerts.getByRole('article', { name: price.code, exact: true });
    await expect(alerts.getByText(`${price.code} · ${companyName}`, { exact: true })).toBeVisible();
    await testInfo.attach('price-list-expiry-alert', { body: await page.screenshot(), contentType: 'image/png' });
    await alert.getByRole('link', { name: 'Tạo bảng giá mới cho Hợp đồng' }).click();
    await expect(page.getByRole('combobox', { name: 'Hợp đồng', exact: true })).toHaveValue(contract.id);
    await page.goto('/bang-gia');
    await alert.getByRole('link', { name: 'Gia hạn bảng giá', exact: true }).click();
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('textbox', { name: /^Ngày kết thúc mới/ }).fill(endDate.split('-').reverse().join('/'));
    await testInfo.attach('price-list-renewal', { body: await page.screenshot(), contentType: 'image/png' });
    const response = page.waitForResponse(res => res.url().endsWith(`/api/v1/pricelists/${price.id}/versions`) && res.request().method() === 'POST');
    await page.getByRole('button', { name: 'Tạo bản gia hạn' }).click();
    const savedResponse = await response;
    expect(savedResponse.status()).toBe(201);
    const renewed = await savedResponse.json();
    expect(renewed).toMatchObject({ status: 'Draft', versionNumber: 2, contractId: contract.id, endDate });
    expect(renewed.lines[0].unitPrice).toBe('1450000.00');
    await expect(page).toHaveURL(new RegExp(`/bang-gia/${renewed.id}$`));
    await page.getByRole('button', { name: 'Gửi duyệt', exact: true }).click();
    await page.getByRole('button', { name: 'Xác nhận gửi', exact: true }).click();
    await expect(page.getByRole('button', { name: 'Gửi duyệt', exact: true })).toHaveCount(0);
    await decide(request, director, renewed.id, 'Approve');
    await page.goto('/bang-gia');
    await expect(page.getByText(`${price.code} · ${companyName}`, { exact: true })).toHaveCount(0);
  });
});
