import { test, expect } from '@playwright/test';

const users = {
  owner: '9a7e3c51-2d4b-4f6a-8c1e-000000000001',
  otherOwner: '9a7e3c51-2d4b-4f6a-8c1e-000000000002',
  manager: '9a7e3c51-2d4b-4f6a-8c1e-000000000003',
};
let sequence = 0;

async function prepareContract(page, request) {
  const response = await request.post('/api/v1/customers', {
    headers: { 'X-Dev-User': users.owner },
    data: {
      name: `Contract navigation ${Date.now()}-${++sequence}`,
      taxCode: String(9700000000 + (Date.now() + sequence) % 100000000),
      address: 'Cảng ABC', representative: 'Nguyễn An', contactPerson: 'Trần Bình', phone: '0901234567',
    },
  });
  expect(response.status(), await response.text()).toBe(201);
  const customer = await response.json();
  await page.addInitScript(user => {
    if (!localStorage.getItem('qtkd.devUserId')) localStorage.setItem('qtkd.devUserId', user);
  }, users.owner);
  await page.goto(`/khach-hang?id=${customer.id}`);
  await page.getByRole('button', { name: 'Tạo hợp đồng', exact: true }).click();
  await page.getByLabel(/Tên hợp đồng/).fill(customer.name);
  await page.getByLabel(/Ngày bắt đầu/).fill('01/12/2026');
  await page.getByLabel(/Ngày kết thúc/).fill('30/11/2027');
  await page.locator('main textarea').nth(0).fill('Thanh toán trong 30 ngày.');
  await page.locator('main textarea').nth(1).fill('Vận chuyển hàng hóa.');
}

async function saveContract(page) {
  const pending = page.waitForResponse(response => response.url().endsWith('/api/v1/contracts') && response.request().method() === 'POST');
  await page.getByRole('button', { name: 'Lưu nháp', exact: true }).click();
  const response = await pending;
  expect(response.status(), await response.text()).toBe(201);
  await expect(page.getByText('Đã lưu hợp đồng nháp', { exact: true })).toBeVisible();
  return response.json();
}

for (const [name, input, typed] of [['dot', '1234.56', false], ['comma', '1234,56', false], ['typed', '1234.56', true]]) {
  test(`USD decimal ${name} preserves the entered amount`, async ({ page, request }) => {
    await prepareContract(page, request);
    await page.locator('main select').selectOption('USD');
    const value = page.getByLabel(/Giá trị hợp đồng/);
    if (typed) await value.pressSequentially(input);
    else await value.fill(input);
    const saved = await saveContract(page);
    expect(saved.value).toBe(1234.56);
    const loaded = await request.get(`/api/v1/contracts/${saved.id}`, { headers: { 'X-Dev-User': users.owner } });
    expect((await loaded.json()).value).toBe(1234.56);
  });
}

test('invalid amounts stay visible and block saving', async ({ page, request }) => {
  await prepareContract(page, request);
  await page.locator('main select').selectOption('USD');
  let posts = 0;
  page.on('request', request => { if (request.method() === 'POST' && request.url().endsWith('/api/v1/contracts')) posts++; });
  for (const input of ['-100', '12.345', '1e6', '2.400.000']) {
    await page.getByLabel(/Giá trị hợp đồng/).fill(input);
    await page.getByRole('button', { name: 'Lưu nháp', exact: true }).click();
    await expect(page.getByLabel(/Giá trị hợp đồng/)).toHaveAttribute('aria-invalid', 'true');
    await expect(page.getByLabel(/Giá trị hợp đồng/)).toHaveValue(input);
  }
  expect(posts).toBe(0);
});

test('saved contracts reopen from the list and survive reload with scoped access', async ({ page, request }) => {
  await prepareContract(page, request);
  await page.getByLabel(/Giá trị hợp đồng/).fill('2400000000');
  const contract = await saveContract(page);
  await expect(page).toHaveURL(new RegExp(`/hop-dong/${contract.id}$`));
  await page.reload();
  await expect(page.locator('main').getByRole('heading', { level: 1 })).toContainText(contract.code);
  await page.getByRole('button', { name: 'Danh sách hợp đồng', exact: true }).click();
  await expect(page).toHaveURL(/\/hop-dong$/);
  await page.getByLabel('Tìm hợp đồng').fill(contract.code);
  await page.getByLabel('Trạng thái').selectOption('Approved');
  await expect(page.getByText('Không có hợp đồng khớp bộ lọc.', { exact: true })).toBeVisible();
  await page.getByLabel('Trạng thái').selectOption('Draft');
  await page.getByRole('button', { name: `Mở hợp đồng ${contract.code}`, exact: true }).click();
  await expect(page.locator('main').getByRole('heading', { level: 1 })).toContainText(contract.code);

  await Promise.all([
    page.waitForNavigation({ waitUntil: 'domcontentloaded' }),
    page.getByLabel('Đang đóng vai (chỉ môi trường dev)').selectOption(users.otherOwner),
  ]);
  await expect(page.getByText('Không tìm thấy hợp đồng hoặc bạn không có quyền xem.', { exact: true })).toBeVisible();
  await page.goto('/hop-dong');
  await page.getByLabel('Tìm hợp đồng').fill(contract.code);
  await expect(page.getByRole('button', { name: `Mở hợp đồng ${contract.code}`, exact: true })).toHaveCount(0);

  await Promise.all([
    page.waitForNavigation({ waitUntil: 'domcontentloaded' }),
    page.getByLabel('Đang đóng vai (chỉ môi trường dev)').selectOption(users.manager),
  ]);
  await page.getByLabel('Tìm hợp đồng').fill(contract.code);
  await page.getByRole('button', { name: `Mở hợp đồng ${contract.code}`, exact: true }).click();
  await expect(page.locator('main').getByRole('heading', { level: 1 })).toContainText(contract.code);
  await expect(page.getByRole('button', { name: 'Gửi duyệt', exact: true })).toHaveCount(0);
});

test('contract list offers creation and cancellation returns to the list', async ({ page }) => {
  await page.addInitScript(user => localStorage.setItem('qtkd.devUserId', user), users.owner);
  await page.goto('/hop-dong');
  await page.getByRole('button', { name: 'Tạo hợp đồng', exact: true }).click();
  await expect(page).toHaveURL(/\/hop-dong\/tao-moi$/);
  await page.getByRole('button', { name: 'Hủy', exact: true }).click();
  await expect(page.locator('main').getByRole('heading', { level: 1 })).toHaveText('Danh sách hợp đồng');
});

test('first visit reloads the list after the default development user is selected', async ({ page }) => {
  await page.goto('/hop-dong');
  await page.waitForFunction(() => localStorage.getItem('qtkd.devUserId'));
  // Seed đầu tiên theo tên là Giám đốc: có danh tính nhưng không thuộc Kinh doanh.
  await expect(page.getByText('Chỉ Nhân viên Kinh doanh và Trưởng phòng Kinh doanh được xem danh sách hợp đồng.', { exact: true })).toBeVisible();
  await expect(page.getByText('Hãy chọn người dùng để xem danh sách hợp đồng.', { exact: true })).toHaveCount(0);
});
