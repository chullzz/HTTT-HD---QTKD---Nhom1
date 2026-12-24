import { test, expect } from '@playwright/test';

test.beforeEach(async ({ page }) => {
  await page.goto('/');
  await page.getByPlaceholder('admin hoặc minhanh@abc.local').fill('minhanh');
  await page.locator('input[type=password]').fill('Admin@123');
  await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click();
  await expect(page.getByPlaceholder('admin hoặc minhanh@abc.local')).toHaveCount(0);
});

test('Enter validates a new price list and focuses the first invalid field', async ({ page }) => {
  await page.goto('/bang-gia/tao-moi');
  await page.getByLabel('Đơn giá dòng 1').press('Enter');
  await expect(page.getByText('Hãy chọn Khách hàng.', { exact: true })).toBeVisible();
  await expect(page.getByRole('combobox', { name: 'Khách hàng', exact: true })).toBeFocused();
  await page.screenshot({ path: test.info().outputPath('validation.png') });
});

test('customer form focuses the first error and Escape dismisses cancellation without losing edits', async ({ page }) => {
  await page.goto('/khach-hang');
  const name = page.getByLabel('Tên khách hàng', { exact: false }).first();
  await name.press('Enter');
  await expect(page.getByLabel('Mã số thuế').first()).toBeFocused({ timeout: 3000 });
  await name.fill('Công ty kiểm thử');
  await page.getByRole('button', { name: 'Hủy', exact: true }).click();
  await expect(page.getByRole('dialog')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(name).toHaveValue('Công ty kiểm thử');
});
