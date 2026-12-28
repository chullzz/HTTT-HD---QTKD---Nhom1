import { readFileSync } from 'node:fs';
import { expect } from '@playwright/test';
import { password } from './api.mjs';

const samplePdf = readFileSync(new URL('../fixtures/contract.pdf', import.meta.url));

/** Tệp PDF mẫu để đính kèm, dùng được cho cả form trên trình duyệt và multipart của API. */
export const pdfFile = (name) => ({ name, mimeType: 'application/pdf', buffer: samplePdf });

/** Đổi `2026-12-28` thành `28/12/2026` như ô nhập ngày trên giao diện. */
export const toDmy = (iso) => iso.split('-').reverse().join('/');

/** Nhãn của ô nhiều dòng chưa gắn với ô nhập (không có htmlFor), nên chọn ô đứng ngay sau nhãn. */
export const textareaAfter = (page, label) => page.locator('label').filter({ hasText: label }).locator('xpath=following::textarea[1]');

/** Thao tác trên giao diện rồi trả về phản hồi API mà thao tác đó gây ra. */
export async function responseOf(page, method, path, action) {
  const response = page.waitForResponse((res) => new URL(res.url()).pathname === `/api/v1${path}` && res.request().method() === method);
  await action();
  return response;
}

/** Các cửa sổ trình duyệt của một lượt E2E: mỗi lần đăng nhập dùng một phiên riêng, như mỗi người một máy. */
export function openDesk(browser, testInfo) {
  const contexts = [];
  const openPage = async () => {
    const context = await browser.newContext();
    contexts.push(context);
    return context.newPage();
  };
  const attachPage = async (page, name) =>
    testInfo.attach(name, { body: await page.screenshot({ fullPage: true }), contentType: 'image/png' });
  const signIn = async (username) => {
    const page = await openPage();
    await page.goto('/');
    await page.getByPlaceholder('admin hoặc minhanh@abc.local').fill(username);
    await page.locator('input[type=password]').fill(password);
    await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click();
    await expect(page.getByPlaceholder('admin hoặc minhanh@abc.local')).toHaveCount(0);
    return page;
  };
  const signInPortal = async (email, portalPassword) => {
    const page = await openPage();
    await page.goto('/cong-khach-hang/dang-nhap');
    await page.getByPlaceholder('doanh-nghiep@example.com').fill(email);
    await page.locator('input[type=password]').fill(portalPassword);
    await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click();
    await expect(page).not.toHaveURL(/dang-nhap/);
    return page;
  };
  /** Dịch vụ ký mô phỏng mở ở tab riêng; Ban Giám đốc xác thực ở đó rồi kết quả về qua callback. */
  const directorSigns = async (sessionId, screenshot) => {
    const page = await signIn('duchung');
    const pdf = await responseOf(page, 'GET', `/signing-sessions/${sessionId}/pdf`, () => page.goto(`/ky-dien-tu/${sessionId}`));
    expect(pdf.status()).toBe(200);
    await page.getByRole('checkbox').check();
    if (screenshot) await attachPage(page, screenshot);
    const popupEvent = page.waitForEvent('popup');
    await page.getByRole('button', { name: 'Xác nhận và chuyển sang ký điện tử' }).click();
    const popup = await popupEvent;
    await popup.getByRole('button', { name: /^Xác thực chữ ký số/ }).click();
    await expect(popup.getByText('Đã gửi callback kết quả', { exact: false })).toBeVisible();
  };
  const close = () => Promise.all(contexts.map((context) => context.close()));
  return { attachPage, signIn, signInPortal, directorSigns, close };
}
