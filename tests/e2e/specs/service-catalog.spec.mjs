import { test, expect } from '@playwright/test';
import { mkdir } from 'node:fs/promises';

test.use({ actionTimeout: 10_000 });

const admin = '9a7e3c51-2d4b-4f6a-8c1e-000000000007';
const sales = '9a7e3c51-2d4b-4f6a-8c1e-000000000001';

test('admin manages three catalogs, validates duplicates, locks used tax and confirms deactivate/delete', async ({ page }) => {
  const suffix = `${Date.now()}`;
  const unit = `Chuyến ${suffix}`;
  const tax = `Thuế thử ${suffix}`;
  const name = `Vận chuyển ${suffix}`;
  const code = `VC-${suffix}`;
  const browserErrors = [];
  page.on('pageerror', error => browserErrors.push(error.message));
  await page.addInitScript(id => {
    if (!localStorage.getItem('qtkd.devUserId')) localStorage.setItem('qtkd.devUserId', id);
  }, admin);
  await page.goto('/danh-muc-dich-vu');
  await expect(page.getByRole('button', { name: 'Thêm dịch vụ', exact: true })).toBeEnabled();

  await page.getByRole('tab', { name: 'Đơn vị tính', exact: true }).click();
  await page.getByRole('button', { name: 'Thêm đơn vị tính', exact: true }).click();
  await page.getByLabel('Tên đơn vị tính').fill(unit);
  await page.getByLabel('Mô tả').fill('Đơn vị kiểm thử giao diện');
  await page.getByRole('button', { name: 'Lưu', exact: true }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(page.getByRole('row').filter({ hasText: unit })).toBeVisible();

  await page.getByRole('tab', { name: 'Thuế suất', exact: true }).click();
  await page.getByRole('button', { name: 'Thêm thuế suất', exact: true }).click();
  await page.getByLabel('Tên thuế suất').fill(tax);
  await page.getByLabel('Tỷ lệ (%)').fill('8');
  await page.getByRole('button', { name: 'Lưu', exact: true }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);

  await page.getByRole('tab', { name: 'Dịch vụ', exact: true }).click();
  await page.getByRole('button', { name: 'Thêm dịch vụ', exact: true }).click();
  await page.getByLabel('Mã dịch vụ').fill(code);
  await page.getByLabel('Tên dịch vụ').fill(name);
  await page.getByRole('dialog').getByLabel('Nhóm dịch vụ').selectOption({ label: 'Vận chuyển' });
  await page.getByLabel('Đơn vị tính', { exact: false }).selectOption({ label: unit });
  await page.getByLabel('Thuế suất mặc định').selectOption({ label: `${tax} (8%)` });
  await page.getByLabel('Bắt buộc trên bảng thanh toán').check();
  await page.getByLabel('Mô tả').fill('Dịch vụ kiểm thử Task-30');
  await page.getByRole('button', { name: 'Lưu', exact: true }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await page.getByLabel('Tìm kiếm').fill(code);
  let row = page.getByRole('row').filter({ hasText: code });
  await expect(row).toContainText('8%');
  await expect(row).toContainText('Đang sử dụng');
  await mkdir('../../docs/testing/task-30', { recursive: true });
  await page.screenshot({ path: '../../docs/testing/task-30/catalog.png', fullPage: true });

  await row.getByRole('button', { name: `Sửa ${name}`, exact: true }).click();
  await page.getByLabel('Tên dịch vụ').fill(`${name} cập nhật`);
  await page.getByRole('button', { name: 'Lưu', exact: true }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await page.reload();
  await expect(page.getByText(`${name} cập nhật`, { exact: true })).toBeVisible();

  // Gửi trùng mã bằng form thật: thông báo lỗi và giữ nguyên dữ liệu đã nhập.
  await page.getByRole('button', { name: 'Thêm dịch vụ', exact: true }).click();
  await page.getByLabel('Mã dịch vụ').fill(code.toLowerCase());
  await page.getByLabel('Tên dịch vụ').fill('Không được mất dữ liệu');
  await page.getByRole('dialog').getByLabel('Nhóm dịch vụ').selectOption({ label: 'Vận chuyển' });
  await page.getByLabel('Đơn vị tính', { exact: false }).selectOption({ label: unit });
  await page.getByLabel('Thuế suất mặc định').selectOption({ label: `${tax} (8%)` });
  await page.getByRole('button', { name: 'Lưu', exact: true }).click();
  await expect(page.getByRole('dialog').getByText('Mã dịch vụ đã tồn tại.', { exact: true }).first()).toBeVisible();
  await expect(page.getByLabel('Tên dịch vụ')).toHaveValue('Không được mất dữ liệu');
  await page.getByRole('button', { name: 'Hủy', exact: true }).click();

  await page.getByRole('tab', { name: 'Thuế suất', exact: true }).click();
  await page.getByRole('button', { name: `Sửa ${tax}`, exact: true }).click();
  await expect(page.getByLabel('Tỷ lệ (%)')).toBeDisabled();
  await page.getByLabel('Mô tả').fill('Vẫn sửa được mô tả');
  await page.screenshot({ path: '../../docs/testing/task-30/tax-locked.png', fullPage: true });
  await page.getByRole('button', { name: 'Lưu', exact: true }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);

  await page.getByRole('tab', { name: 'Dịch vụ', exact: true }).click();
  await page.getByLabel('Tìm kiếm').fill(code);
  row = page.getByRole('row').filter({ hasText: code });
  await row.getByRole('button', { name: 'Ngừng sử dụng', exact: true }).click();
  await page.getByRole('button', { name: 'Hủy', exact: true }).click();
  await expect(row).toContainText('Đang sử dụng');
  await row.getByRole('button', { name: 'Ngừng sử dụng', exact: true }).click();
  await page.getByRole('button', { name: 'Xác nhận', exact: true }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(row).toContainText('Ngừng sử dụng');
  await page.getByLabel('Trạng thái', { exact: true }).selectOption('Active');
  await expect(row).toHaveCount(0);
  await page.getByLabel('Trạng thái', { exact: true }).selectOption('Inactive');
  await row.getByRole('button', { name: 'Xóa', exact: true }).click();
  await page.getByRole('button', { name: 'Xác nhận', exact: true }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(row).toHaveCount(0);
  await expect(page.getByRole('status')).toHaveText('Đã xóa dịch vụ.');
  expect(browserErrors).toEqual([]);
});

test('sales cannot manage catalogs and the form closes when the user changes', async ({ page }) => {
  await page.addInitScript(id => {
    if (!localStorage.getItem('qtkd.devUserId')) localStorage.setItem('qtkd.devUserId', id);
  }, admin);
  await page.goto('/danh-muc-dich-vu');
  await page.getByRole('button', { name: 'Thêm dịch vụ', exact: true }).click();
  await page.getByLabel('Mã dịch vụ').fill('UNSAVED');
  await page.locator('aside select').selectOption(sales);
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(page.getByText('Chỉ Quản trị hệ thống được quản lý danh mục.', { exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Thêm dịch vụ', exact: true })).toBeDisabled();
});
