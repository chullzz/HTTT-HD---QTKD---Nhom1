import { test, expect } from '@playwright/test';
import { mkdir } from 'node:fs/promises';

const sales = '9a7e3c51-2d4b-4f6a-8c1e-000000000001';
const manager = '9a7e3c51-2d4b-4f6a-8c1e-000000000003';
const legal = '9a7e3c51-2d4b-4f6a-8c1e-000000000004';
const headers = { 'X-Dev-User': sales };
let sequence = 0;
const evidenceDir = '../../docs/testing/task-37';

test.use({ actionTimeout: 10_000 });
test.beforeEach(async ({ page }) => {
  await page.addInitScript(id => {
    if (!localStorage.getItem('qtkd.devUserId')) localStorage.setItem('qtkd.devUserId', id);
  }, sales);
});

async function createCustomer(request) {
  const taxCode = `${Date.now() + sequence++}`.slice(-10);
  const response = await request.post('/api/v1/customers', { headers, data: {
    name: `Khách hàng vòng đời ${taxCode}`, taxCode, address: 'Cảng Cát Lái', representative: 'Trần Hải',
    position: 'Giám đốc', contactPerson: 'Nguyễn Lan', phone: '0903456789', email: 'lan@example.test'
  } });
  expect(response.status(), await response.text()).toBe(201);
  return response.json();
}

async function pendingContract(request, customer) {
  const response = await request.post('/api/v1/contracts', { headers: { ...headers, 'Idempotency-Key': crypto.randomUUID() }, multipart: {
    customerId: customer.id, name: 'Hợp đồng cần cảnh báo', startDate: '2026-11-01', endDate: '2027-11-01',
    value: '1000', currency: 'VND', paymentTerms: 'Thanh toán trong 30 ngày', serviceTerms: 'Vận chuyển',
    files: { name: 'hop-dong.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4\nTask-37 contract\n%%EOF') }
  } });
  expect(response.status(), await response.text()).toBe(201);
  const contract = await response.json();
  const submitted = await request.post(`/api/v1/contracts/${contract.id}/submit`, { headers });
  expect(submitted.status(), await submitted.text()).toBe(200);
  return submitted.json();
}

async function screenshot(page, name) {
  await mkdir(evidenceDir, { recursive: true });
  await page.evaluate(() => window.scrollTo(0, 0));
  await page.screenshot({ path: `${evidenceDir}/${name}.png`, fullPage: true });
}

test('sales finds, edits, suspends and reactivates the same customer with a pending contract warning', async ({ page, request }) => {
  const customer = await createCustomer(request);
  const contract = await pendingContract(request, customer);
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  await page.goto('/khach-hang');
  await page.getByLabel('Tìm khách hàng').fill(customer.taxCode);
  const row = page.getByRole('row').filter({ hasText: customer.taxCode });
  await expect(row).toContainText(customer.code);
  await screenshot(page, 'customer-list');
  await row.getByRole('button').click();
  await expect(page.getByRole('heading', { name: customer.name, exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Chỉnh sửa', exact: true }).click();
  await expect(page.getByLabel('Mã khách hàng', { exact: true })).toHaveAttribute('readonly');
  await page.getByLabel('Tên khách hàng', { exact: false }).fill('Tên đã chỉnh sửa Task-37');
  await page.getByLabel('Email', { exact: false }).fill('invalid-email');
  await page.getByRole('button', { name: 'Lưu thay đổi', exact: true }).click();
  await expect(page.getByText('Email không đúng định dạng.', { exact: true })).toBeVisible();
  await expect(page.getByLabel('Tên khách hàng', { exact: false })).toHaveValue('Tên đã chỉnh sửa Task-37');
  await page.getByLabel('Email', { exact: false }).fill('updated@example.test');
  await page.getByRole('button', { name: 'Lưu thay đổi', exact: true }).click();
  await expect(page.getByRole('status')).toHaveText('Đã cập nhật thông tin khách hàng.');
  await page.getByRole('button', { name: 'Chỉnh sửa', exact: true }).click();
  await page.getByRole('button', { name: 'Lưu thay đổi', exact: true }).click();
  await expect(page.getByRole('status')).toHaveText('Không có thay đổi.');
  await page.getByRole('button', { name: 'Tạm ngưng', exact: true }).click();
  const modal = page.getByRole('dialog');
  await expect(modal).toContainText(contract.code);
  await expect(modal.getByRole('button', { name: 'Xác nhận', exact: true })).toBeDisabled();
  await modal.getByLabel('Lý do').fill('Chờ đối soát công nợ');
  await screenshot(page, 'suspend-warning');
  await modal.getByRole('button', { name: 'Hủy', exact: true }).click();
  await expect(page.getByRole('button', { name: 'Tạm ngưng', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Tạm ngưng', exact: true }).click();
  await modal.getByLabel('Lý do').fill('Chờ đối soát công nợ');
  await modal.getByRole('button', { name: 'Xác nhận', exact: true }).click();
  await expect(modal).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Tạo hợp đồng', exact: true })).toBeDisabled();
  await expect(page.getByText('Chờ đối soát công nợ', { exact: true })).toBeVisible();
  const active = await request.get('/api/v1/customers?status=Active', { headers });
  expect((await active.json()).some(c => c.id === customer.id)).toBe(false);
  const existing = await request.get(`/api/v1/contracts/${contract.id}`, { headers });
  expect((await existing.json()).status).toBe('PendingApproval');
  await page.getByRole('button', { name: 'Kích hoạt lại', exact: true }).click();
  await expect(modal.getByRole('button', { name: 'Xác nhận', exact: true })).toBeDisabled();
  await modal.getByLabel('Lý do').fill('Đã hoàn tất đối soát');
  await modal.getByRole('button', { name: 'Xác nhận', exact: true }).click();
  await expect(page.getByRole('button', { name: 'Tạo hợp đồng', exact: true })).toBeEnabled();
  await expect(page.getByText('Chờ đối soát công nợ', { exact: true })).toBeVisible();
  await screenshot(page, 'reactivated-customer');
  const latest = await request.get(`/api/v1/customers/${customer.id}`, { headers });
  const saved = await latest.json();
  expect(saved.code).toBe(customer.code);
  expect(saved.createdBy).toEqual(customer.createdBy);
  expect(saved.version).toBe(4);
  expect(errors).toEqual([]);
});

test('stale edit reloads latest data and cancelling an edit does not save', async ({ page, request }) => {
  const customer = await createCustomer(request);
  await page.goto(`/khach-hang?id=${customer.id}`);
  await page.getByRole('button', { name: 'Chỉnh sửa', exact: true }).click();
  await page.getByLabel('Tên khách hàng', { exact: false }).fill('Bản sửa chưa lưu');
  const response = await request.put(`/api/v1/customers/${customer.id}`, {
    headers: { 'X-Dev-User': manager }, data: { ...customer, name: 'Bản sửa từ đồng nghiệp' }
  });
  expect(response.status(), await response.text()).toBe(200);
  await page.getByRole('button', { name: 'Lưu thay đổi', exact: true }).click();
  await expect(page.getByText('Hồ sơ vừa được người khác thay đổi. Vui lòng tải lại dữ liệu mới nhất.', { exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Bản sửa từ đồng nghiệp', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Chỉnh sửa', exact: true }).click();
  await page.getByLabel('Tên khách hàng', { exact: false }).fill('Bỏ bản sửa');
  await page.getByRole('button', { name: 'Hủy', exact: true }).click();
  await page.getByRole('button', { name: 'Ở lại', exact: true }).click();
  await expect(page.getByLabel('Tên khách hàng', { exact: false })).toHaveValue('Bỏ bản sửa');
  await page.getByRole('button', { name: 'Hủy', exact: true }).click();
  await page.getByRole('button', { name: 'Bỏ thông tin', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Bản sửa từ đồng nghiệp', exact: true })).toBeVisible();
  const saved = await (await request.get(`/api/v1/customers/${customer.id}`, { headers })).json();
  expect(saved.name).toBe('Bản sửa từ đồng nghiệp');
});

test('list filters suspended customers and another department cannot edit customer details', async ({ page, request }) => {
  const customer = await createCustomer(request);
  const suspend = await request.post(`/api/v1/customers/${customer.id}/suspend`, { headers, data: { reason: 'Đang đối soát', version: 1 } });
  expect(suspend.status()).toBe(200);
  await page.goto('/khach-hang');
  await page.getByLabel('Tìm khách hàng').fill(customer.taxCode);
  await page.getByLabel('Trạng thái', { exact: true }).selectOption('Active');
  await expect(page.getByRole('row').filter({ hasText: customer.taxCode })).toHaveCount(0);
  await page.getByLabel('Trạng thái', { exact: true }).selectOption('Suspended');
  await page.getByRole('row').filter({ hasText: customer.taxCode }).getByRole('button').click();
  await page.getByRole('button', { name: 'Chỉnh sửa', exact: true }).click();
  await page.getByLabel('Đang đóng vai (chỉ môi trường dev)').selectOption(legal);
  await expect(page.getByRole('button', { name: 'Chỉnh sửa', exact: true })).toHaveCount(0);
  await expect(page.getByRole('dialog')).toHaveCount(0);
  const response = await request.put(`/api/v1/customers/${customer.id}`, { headers: { 'X-Dev-User': legal }, data: { ...customer, name: 'Không được sửa' } });
  expect(response.status()).toBe(403);
});
