import { randomInt, randomUUID } from 'node:crypto';
import { test, expect } from '@playwright/test';
import { call, decide, findPending, login, portalLogin, send } from '../support/api.mjs';
import { openDesk, pdfFile, responseOf, textareaAfter, toDmy } from '../support/desk.mjs';

const portalPassword = 'Khach@123';
// Thao tác không tìm thấy nút hay ô thì dừng sớm, thay vì chờ hết thời gian của cả chuỗi.
test.use({ actionTimeout: 20_000 });


const isoDay = (offset) => new Date(Date.now() + offset * 86_400_000).toISOString().slice(0, 10);
const statuses = (responses) => responses.map((res) => res.status).sort();

// Một Khách hàng mới đi hết vòng đời: Hợp đồng → Phụ lục → Bảng giá → Duyệt và Ký → Sản lượng → Bảng thanh toán → Công nợ → Thu tiền.
// Các bước có nhãn "5.5" kiểm ràng buộc kỹ thuật ở mục 5.5 của đề bài ngay trên hồ sơ đang chạy.
test('Full system: from a new customer to a settled receivable', async ({ request, browser }, testInfo) => {
  test.setTimeout(360_000);
  const desk = openDesk(browser, testInfo);
  const taxCode = String(randomInt(1_000_000_000, 10_000_000_000));
  const companyName = `Công ty Vận tải E2E ${taxCode}`;
  const email = `e2e-${taxCode}@example.com`;
  const startDate = isoDay(-40);
  const endDate = isoDay(320);
  const period = { start: isoDay(-20), end: isoDay(-11), name: `Kỳ E2E ${taxCode}` };
  const newPaymentTerms = 'Thanh toán trong 20 ngày kể từ ngày phát hành Bảng thanh toán.';

  const [admin, sales, otherSales, legal, legalPeer, director, operator, operationsHead, accountant, otherAccountant] = await Promise.all(
    ['admin', 'minhanh', 'vanbinh', 'quocminh', 'thitrang', 'duchung', 'minhhoang', 'quanghuy', 'thuhuong', 'baongoc'].map((user) => login(request, user)));
  const services = await call(request, 'GET', '/services', 200, { token: admin });
  const [handling, transport] = ['DV-BX-01', 'DV-VC-01'].map((code) => services.find((item) => item.code === code));
  expect(handling && transport, 'Run the backend in Development with the business seed enabled').toBeDefined();

  const sessionOf = (id) => call(request, 'GET', `/signing-sessions/${id}`, 200, { token: director });
  const waitUntilSigning = (id) => expect.poll(async () => (await sessionOf(id)).status, { timeout: 40_000 }).toBe('Signing');
  const customerSigns = async (page, sessionId) => {
    const otp = await responseOf(page, 'POST', `/customer-portal/signing-sessions/${sessionId}/otp`,
      () => page.getByRole('button', { name: 'Gửi mã OTP', exact: true }).click());
    await page.getByRole('checkbox').check();
    await page.getByLabel(/^Mã xác thực OTP/).fill((await otp.json()).devOtpCode);
    const signed = await responseOf(page, 'POST', `/customer-portal/signing-sessions/${sessionId}/sign`,
      () => page.getByRole('button', { name: 'Xác nhận ký điện tử', exact: true }).click());
    expect(signed.status()).toBe(200);
    await expect(page.getByText('Phiên ký đã hoàn tất', { exact: true })).toBeVisible();
    const session = await sessionOf(sessionId);
    expect(session.status).toBe('Signed');
    expect(session.signRounds.map((round) => round.status)).toEqual(['Signed', 'Signed']);
  };

  try {
    const salesPage = await desk.signIn('minhanh');

    /** Mở hộp thoại Gửi duyệt; trả về hàm bấm xác nhận để gửi cùng lúc với yêu cầu khác. */
    const openSubmitDialog = async (id) => {
      await salesPage.goto(`/hop-dong/${id}`);
      await salesPage.getByRole('button', { name: 'Gửi duyệt', exact: true }).click();
      const confirm = salesPage.getByRole('button', { name: 'Xác nhận gửi duyệt', exact: true });
      await expect(confirm).toBeEnabled();
      return () => responseOf(salesPage, 'POST', `/contracts/${id}/submit`, () => confirm.click());
    };

    const customer = await test.step('1. Khách hàng: Sales creates the customer and the customer opens a portal account', async () => {
      await salesPage.goto('/khach-hang');
      for (const [name, value] of Object.entries({
        name: companyName, taxCode, address: '12 Nguyễn Tất Thành, Quận 4', representative: 'Trần Hải', contactPerson: 'Lê Mai', phone: '0912345678', email,
      })) {
        await salesPage.locator(`[name="${name}"]`).fill(value);
      }
      const saved = await responseOf(salesPage, 'POST', '/customers', () => salesPage.getByRole('button', { name: 'Lưu khách hàng', exact: true }).click());
      expect(saved.status()).toBe(201);
      const account = await call(request, 'POST', '/customer-portal/accounts', 201, {
        data: { email, password: portalPassword, confirmPassword: portalPassword, companyName, taxCode, phone: '0912345678', contactName: 'Lê Mai' },
      });
      await call(request, 'POST', '/customer-portal/accounts/activate', 200, { data: { token: new URL(account.activationUrl).searchParams.get('token') } });
      return saved.json();
    });
    const portal = await portalLogin(request, email, portalPassword);
    const otherPortal = await portalLogin(request, 'portal@tancang-demo.vn', 'Khachhang@123');

    const contract = await test.step('2. Hợp đồng: Sales drafts a contract', async () => {
      await salesPage.goto('/hop-dong/tao-moi');
      await salesPage.getByRole('textbox', { name: /^Tên hợp đồng/ }).fill(`Hợp đồng dịch vụ cảng ${taxCode}`);
      await salesPage.getByRole('button', { name: 'Chọn khách hàng' }).click();
      await salesPage.getByPlaceholder('Tìm theo tên, mã khách hàng hoặc mã số thuế').fill(taxCode);
      await salesPage.getByText(companyName, { exact: true }).click();
      await salesPage.getByRole('textbox', { name: /^Ngày bắt đầu/ }).fill(toDmy(startDate));
      await salesPage.getByRole('textbox', { name: /^Ngày kết thúc/ }).fill(toDmy(endDate));
      await salesPage.getByRole('textbox', { name: /^Giá trị hợp đồng/ }).fill('1.800.000.000');
      await textareaAfter(salesPage, /^Điều khoản thanh toán/).fill('Thanh toán trong 30 ngày.');
      await textareaAfter(salesPage, /^Điều khoản dịch vụ/).fill('Bốc xếp container tại cầu cảng.');
      await salesPage.locator('input[type=file]').setInputFiles(pdfFile('hop-dong.pdf'));
      const saved = await responseOf(salesPage, 'POST', '/contracts', () => salesPage.locator('button[type=submit]').click());
      expect(saved.status()).toBe(201);
      return saved.json();
    });
    const contractPath = `/contracts/${contract.id}`;

    const contractSession = await test.step('3. Phê duyệt Hợp đồng (5.5 Double submit, Race condition, Phân quyền theo ngữ cảnh)', async () => {
      await call(request, 'POST', `${contractPath}/submit`, 403, { token: otherSales });
      // Double submit: gửi trên giao diện cùng lúc với hai lần gửi trùng, chỉ tạo một Lượt duyệt.
      const confirmSubmit = await openSubmitDialog(contract.id);
      const [submitted, ...repeats] = await Promise.all([
        confirmSubmit(), ...[1, 2].map(() => send(request, 'POST', `${contractPath}/submit`, { token: sales }))]);
      expect([submitted.status(), ...repeats.map((res) => res.status)]).toEqual([200, 200, 200]);
      const pending = (await call(request, 'GET', '/approvals/pending', 200, { token: legal })).filter((item) => item.documentId === contract.id);
      expect(pending).toHaveLength(1);
      const decision = `/approvals/${pending[0].instanceId}/decision`;

      // Phân quyền theo ngữ cảnh: Giám đốc có quyền duyệt nhưng chưa tới lượt; Người phụ trách không được giao bước nào.
      expect(await findPending(request, director, contract.id)).toBeUndefined();
      for (const token of [director, sales]) await call(request, 'POST', decision, 403, { token, data: { decision: 'Approve' } });

      // Race condition: hai Nhân viên Pháp chế cùng được giao bước này và bấm Đồng ý cùng lúc.
      const race = await Promise.all([legal, legalPeer].map((token) => send(request, 'POST', decision, { token, data: { decision: 'Approve' } })));
      expect(statuses(race)).toEqual([204, 409]);
      expect(race.find((res) => res.status === 409).body.detail).toMatch(/đã được xử lý/);
      const { currentRound } = await call(request, 'GET', `/approvals/${pending[0].instanceId}`, 200, { token: director });
      expect(currentRound.steps.map((step) => step.status)).toEqual(['Completed', 'InProgress']);

      // Hợp đồng đã tới ngày hiệu lực sẽ sang Hiệu lực ở lượt chạy nền kế tiếp, khi đó không gửi ký được nữa. Vì vậy gửi ký ngay sau khi duyệt.
      const { directorCandidates } = await call(request, 'GET', `/signing${contractPath}/preview`, 200, { token: sales });
      const signers = { directorUserId: directorCandidates[0].userId, customerSignerName: 'Lê Mai', customerSignerEmail: email };
      await call(request, 'POST', decision, 204, { token: director, data: { decision: 'Approve' } });
      const { version, canSend } = await call(request, 'GET', `/signing${contractPath}/preview`, 200, { token: sales });
      expect(canSend).toBe(true);
      const { session } = await call(request, 'POST', `/signing${contractPath}/send`, 201, { token: sales, data: { expectedVersion: version, ...signers } });
      return session;
    });

    await test.step('4. Ký điện tử Hợp đồng (5.5 Event/Outbox, Tích hợp ký điện tử)', async () => {
      // Outbox: sự kiện gửi ký được lưu cùng Phiên ký và chỉ đánh dấu xong khi Dịch vụ ký đã nhận.
      await waitUntilSigning(contractSession.id);
      const dispatch = () => call(request, 'GET', `/esign/sessions/${contractSession.id}/dispatch-status`, 200, { token: sales });
      expect((await dispatch()).externalTransactionId).toEqual(expect.any(String));
      await expect.poll(async () => (await dispatch()).outboxEvents.map((event) => `${event.eventType} ${event.status}`).sort(), { timeout: 40_000 })
        .toEqual(['EsignSession.CreateTransaction Processed', 'EsignSession.SendNotification Processed']);

      await call(request, 'GET', `/customer-portal/signing-sessions/${contractSession.id}`, 403, { token: otherPortal });
      await desk.directorSigns(contractSession.id);
      const page = await desk.signInPortal(email, portalPassword);
      await page.goto(`/cong-khach-hang/ky-dien-tu/${contractSession.id}`);
      await customerSigns(page, contractSession.id);
      await desk.attachPage(page, '01-ky-hop-dong');
    });

    await test.step('Tới ngày hiệu lực: the contract becomes active', async () => {
      // Trạng thái duyệt và trạng thái ký tách rời: ký xong không đổi trạng thái Hợp đồng, Hợp đồng sang Hiệu lực theo ngày (ADR 0013).
      await expect.poll(async () => (await call(request, 'GET', contractPath, 200, { token: sales })).status, {
        timeout: 90_000, message: 'Run the backend with Contracts__LifecycleJobIntervalSeconds=30',
      }).toBe('Active');
    });

    const addendum = await test.step('5. Phụ lục: change the payment terms and add a service', async () => {
      const mistake = await call(request, 'POST', `${contractPath}/addenda`, 201, {
        token: sales, multipart: { changeTypes: 'AddService', content: 'Lập nhầm.', effectiveDate: isoDay(-30), files: pdfFile('phu-luc.pdf') },
      });
      await salesPage.goto(`/hop-dong/${mistake.id}`);
      await salesPage.getByRole('button', { name: 'Hủy phụ lục', exact: true }).click();
      await textareaAfter(salesPage, /^Lý do hủy/).fill('Lập nhầm nội dung');
      const cancelled = await responseOf(salesPage, 'POST', `/contracts/${mistake.id}/cancel`,
        () => salesPage.getByRole('button', { name: 'Xác nhận hủy phụ lục', exact: true }).click());
      expect((await cancelled.json()).status).toBe('Cancelled');

      await salesPage.goto(`/hop-dong/${contract.id}`);
      await salesPage.getByRole('button', { name: 'Tạo phụ lục', exact: true }).click();
      await salesPage.getByRole('checkbox', { name: 'Bổ sung dịch vụ' }).check();
      await salesPage.getByRole('checkbox', { name: 'Điều khoản thanh toán' }).check();
      await textareaAfter(salesPage, /^Nội dung thay đổi/).fill('Bổ sung dịch vụ vận chuyển container và rút ngắn thời hạn thanh toán.');
      await textareaAfter(salesPage, /^Điều khoản thanh toán mới/).fill(newPaymentTerms);
      await salesPage.getByRole('textbox', { name: /^Ngày hiệu lực/ }).fill(toDmy(isoDay(-30)));
      await salesPage.locator('input[type=file]').setInputFiles(pdfFile('phu-luc.pdf'));
      const saved = await responseOf(salesPage, 'POST', `${contractPath}/addenda`, () => salesPage.getByRole('button', { name: 'Lưu nháp', exact: true }).click());
      expect(saved.status()).toBe(201);
      const result = await saved.json();
      const confirmSubmit = await openSubmitDialog(result.id);
      expect((await confirmSubmit()).status()).toBe(200);
      await decide(request, legal, result.id, 'Approve');
      await decide(request, director, result.id, 'Approve');
      await expect.poll(async () => (await call(request, 'GET', contractPath, 200, { token: sales })).paymentTerms, { timeout: 90_000 }).toBe(newPaymentTerms);
      await salesPage.goto(`/hop-dong/${contract.id}`);
      await expect(salesPage.getByText(result.code, { exact: false }).first()).toBeVisible();
      await desk.attachPage(salesPage, '02-hop-dong-va-phu-luc');
      return result;
    });

    const price = await test.step('6. Bảng giá: Sales prices both services and the Director approves', async () => {
      await salesPage.goto('/bang-gia/tao-moi');
      await salesPage.getByRole('combobox', { name: 'Khách hàng', exact: true }).selectOption(customer.id);
      await salesPage.getByRole('combobox', { name: 'Hợp đồng', exact: true }).selectOption(contract.id);
      await salesPage.getByRole('textbox', { name: /^Ngày bắt đầu hiệu lực/ }).fill(toDmy(startDate));
      await salesPage.getByRole('textbox', { name: /^Ngày kết thúc hiệu lực/ }).fill(toDmy(endDate));
      await salesPage.getByRole('button', { name: /^Thêm dòng/ }).click();
      for (const [line, service, unitPrice] of [[1, handling, '1.250.000'], [2, transport, '2.000.000']]) {
        await salesPage.getByRole('combobox', { name: `Dịch vụ dòng ${line}`, exact: true }).selectOption(service.id);
        await salesPage.getByRole('textbox', { name: `Đơn giá dòng ${line}`, exact: true }).fill(unitPrice);
      }
      const saved = await responseOf(salesPage, 'POST', '/pricelists', () => salesPage.getByRole('button', { name: 'Lưu nháp', exact: true }).click());
      expect(saved.status()).toBe(201);
      const created = await saved.json();
      await salesPage.getByRole('button', { name: 'Gửi duyệt', exact: true }).click();
      await salesPage.getByRole('button', { name: 'Xác nhận gửi', exact: true }).click();
      await expect(salesPage.getByRole('button', { name: 'Gửi duyệt', exact: true })).toHaveCount(0);
      await decide(request, director, created.id, 'Approve');
      await call(request, 'POST', `/pricelists/${created.id}/activate`, 200, { token: sales });
      return created;
    });

    const periodId = await test.step('7. Sản lượng và khóa kỳ: Operations records volumes, the customer agrees, the period is locked', async () => {
      const page = await desk.signIn('minhhoang');
      await page.goto('/san-luong');
      await page.getByRole('combobox', { name: /^Hợp đồng/ }).selectOption(contract.id);
      await page.getByRole('textbox', { name: /^Từ ngày/ }).fill(toDmy(period.start));
      await page.getByRole('textbox', { name: /^Đến ngày/ }).fill(toDmy(period.end));
      await page.getByRole('textbox', { name: 'Tên kỳ' }).fill(period.name);
      await page.getByRole('button', { name: 'Kiểm tra kỳ', exact: true }).click();
      await page.getByRole('combobox', { name: /^Dịch vụ/ }).selectOption(handling.id);
      await page.getByRole('textbox', { name: /^Ngày phát sinh/ }).fill(toDmy(isoDay(-18)));
      await page.getByRole('textbox', { name: /^Số lượng/ }).fill('24');
      await page.getByRole('textbox', { name: /^Số chứng từ/ }).fill(`PXK-${taxCode}-1`);
      const saved = await responseOf(page, 'POST', '/production-volumes', () => page.getByRole('button', { name: 'Lưu', exact: true }).click());
      expect(saved.status()).toBe(201);
      await desk.attachPage(page, '03-ghi-nhan-san-luong');
      const scope = { contractId: contract.id, periodStart: period.start, periodEnd: period.end };
      await call(request, 'POST', '/production-volumes', 201, {
        token: operator, multipart: { ...scope, serviceId: transport.id, occurrenceDate: isoDay(-15), quantity: '3.5', documentNumber: `PXK-${taxCode}-2` },
      });
      const { periodId: id } = await call(request, 'GET', '/production-periods/context', 200, { token: operator, params: scope });

      await call(request, 'POST', `/production-periods/${id}/reconcile`, 200, { token: operator, data: {} });
      const portalPage = await desk.signInPortal(email, portalPassword);
      await portalPage.goto(`/cong-khach-hang/ho-so-cho-xu-ly/ProductionPeriod/${id}`);
      await portalPage.getByRole('button', { name: 'Xác nhận bảng kê', exact: true }).click();
      const confirmed = await responseOf(portalPage, 'POST', `/customer-portal/pending-documents/ProductionPeriod/${id}/confirm`,
        () => portalPage.getByRole('dialog').getByRole('button', { name: 'Xác nhận bảng kê', exact: true }).click());
      expect(confirmed.status()).toBe(200);
      const locks = await Promise.all([1, 2].map(() => send(request, 'POST', `/production-periods/${id}/lock`, { token: operationsHead })));
      expect(statuses(locks)).toEqual([200, 409]);
      return id;
    });

    const { sheet, accountantPage } = await test.step('8. Bảng thanh toán: Accounting drafts it from the locked period (5.5 Double submit)', async () => {
      const page = await desk.signIn('thuhuong');
      await page.goto('/bang-thanh-toan/lap-moi');
      await page.getByLabel(/^Khách hàng/).selectOption(customer.id);
      await page.getByLabel(/^Hợp đồng/).selectOption(contract.id);
      await page.getByLabel(/^Kỳ sản lượng/).selectOption(periodId);
      await page.getByRole('button', { name: 'Tính bảng thanh toán', exact: true }).click();
      await expect(page.getByText('Bản xem trước bảng thanh toán (Nháp)')).toBeVisible();

      // Double submit: hai lần lưu cùng khóa chỉ tạo một bảng; khóa khác cho cùng kỳ bị chặn.
      const data = { customerId: customer.id, contractId: contract.id, periodId };
      const key = randomUUID();
      const creates = await Promise.all([1, 2].map(() => send(request, 'POST', '/payment-sheets', { token: accountant, key, data })));
      expect(statuses(creates)).toEqual([200, 201]);
      expect(new Set(creates.map((res) => res.body.id)).size).toBe(1);
      const again = await responseOf(page, 'POST', '/payment-sheets', () => page.getByRole('button', { name: 'Lưu bảng thanh toán', exact: true }).click());
      expect(again.status()).toBe(409);
      const created = creates[0].body;
      // 24 × 1.250.000 (thuế 8%) + 3,5 × 2.000.000 (thuế 10%)
      expect(created).toMatchObject({ status: 'Draft', subtotal: 37_000_000, totalTax: 3_100_000, grandTotal: 40_100_000 });
      await page.getByRole('button', { name: `Mở bảng thanh toán ${created.code}` }).click();
      await expect(page.getByRole('heading', { name: `Bảng thanh toán ${created.code}` })).toBeVisible();
      return { sheet: created, accountantPage: page };
    });
    const sheetPath = `/payment-sheets/${sheet.id}`;
    const sheetDetail = () => call(request, 'GET', sheetPath, 200, { token: accountant });

    await test.step('9. Dữ liệu lịch sử (5.5): a newer price list does not change the drafted sheet', async () => {
      const lines = { 'lines[0].serviceId': handling.id, 'lines[0].unitPrice': '1500000', 'lines[1].serviceId': transport.id, 'lines[1].unitPrice': '2300000' };
      const next = await call(request, 'POST', `/pricelists/${price.id}/versions`, 201, {
        token: sales, multipart: { startDate: isoDay(-19), endDate, addendumId: addendum.id, note: 'Tăng giá theo Phụ lục', ...lines },
      });
      await call(request, 'POST', `/pricelists/${next.id}/submit`, 200, { token: sales });
      await decide(request, director, next.id, 'Approve');
      await call(request, 'POST', `/pricelists/${next.id}/activate`, 200, { token: sales });
      const current = await call(request, 'GET', '/customer-portal/price-lists', 200, { token: portal });
      expect(current.find((item) => item.isCurrent).id).toBe(next.id);

      const detail = await sheetDetail();
      expect(detail.grandTotal).toBe(40_100_000);
      expect(detail.lines.map((line) => [line.priceListId, line.unitPrice]).sort()).toEqual([[price.id, 1_250_000], [price.id, 2_000_000]]);
    });

    await test.step('10. Đối soát và duyệt Bảng thanh toán', async () => {
      await call(request, 'POST', `${sheetPath}/submit`, 403, { token: otherAccountant });
      await call(request, 'POST', `${sheetPath}/submit`, 409, { token: accountant });
      await accountantPage.getByRole('button', { name: 'Gửi đối soát', exact: true }).click();
      const sent = await responseOf(accountantPage, 'POST', `${sheetPath}/send-reconciliation`,
        () => accountantPage.getByRole('dialog').getByRole('button', { name: 'Gửi đối soát', exact: true }).click());
      expect(sent.status()).toBe(200);

      const page = await desk.signInPortal(email, portalPassword);
      await page.goto(`/cong-khach-hang/ho-so-cho-xu-ly/PaymentSheet/${sheet.id}`);
      await page.getByRole('button', { name: 'Xác nhận bảng thanh toán', exact: true }).click();
      const confirmed = await responseOf(page, 'POST', `/customer-portal/pending-documents/PaymentSheet/${sheet.id}/confirm`,
        () => page.getByRole('dialog').getByRole('button', { name: 'Xác nhận bảng thanh toán', exact: true }).click());
      expect(confirmed.status()).toBe(200);

      expect((await sheetDetail()).status).toBe('CustomerAgreed');
      await call(request, 'POST', `${sheetPath}/submit`, 200, { token: accountant });
      const { instanceId } = await findPending(request, director, sheet.id);
      const directorPage = await desk.signIn('duchung');
      await directorPage.goto(`/ho-so-cho-duyet/${instanceId}`);
      await directorPage.getByRole('button', { name: 'Đồng ý', exact: true }).click();
      await desk.attachPage(directorPage, '04-duyet-bang-thanh-toan');
      const approved = await responseOf(directorPage, 'POST', `/approvals/${instanceId}/decision`,
        () => directorPage.getByRole('button', { name: 'Xác nhận Đồng ý', exact: true }).click());
      expect(approved.status()).toBe(204);
      expect((await sheetDetail()).status).toBe('Approved');
      await call(request, 'POST', `${sheetPath}/publish`, 409, { token: accountant, data: { dueDate: isoDay(20) } });
    });

    const receivable = await test.step('11. Ký, phát hành và ghi Công nợ', async () => {
      await accountantPage.reload();
      await accountantPage.getByRole('button', { name: 'Gửi ký điện tử', exact: true }).click();
      const sent = await responseOf(accountantPage, 'POST', `/signing/payment-sheets/${sheet.id}/send`,
        () => accountantPage.getByRole('button', { name: 'Xác nhận gửi ký', exact: true }).click());
      expect(sent.ok()).toBe(true);
      const { session } = await sent.json();
      await waitUntilSigning(session.id);
      await desk.directorSigns(session.id);
      const page = await desk.signInPortal(email, portalPassword);
      await page.goto(`/cong-khach-hang/bang-thanh-toan/${sheet.id}`);
      await page.getByRole('link', { name: 'Ký điện tử bảng thanh toán' }).click();
      await customerSigns(page, session.id);
      expect((await sheetDetail()).status).toBe('SigningComplete');

      await accountantPage.reload();
      await accountantPage.getByRole('button', { name: 'Phát hành', exact: true }).click();
      await expect(accountantPage.getByRole('dialog').getByText(newPaymentTerms)).toBeVisible();
      const published = await responseOf(accountantPage, 'POST', `${sheetPath}/publish`,
        () => accountantPage.getByRole('button', { name: 'Xác nhận phát hành', exact: true }).click());
      expect(published.status()).toBe(200);
      await expect(accountantPage.getByRole('button', { name: 'Tải bản PDF đã ký' })).toBeVisible();
      await desk.attachPage(accountantPage, '05-phat-hanh-va-cong-no');
      await call(request, 'POST', `${sheetPath}/publish`, 409, { token: accountant, data: { dueDate: isoDay(20) } });
      const detail = await sheetDetail();
      expect(detail).toMatchObject({ status: 'Published', receivable: { totalAmount: 40_100_000, paidAmount: 0, remainingAmount: 40_100_000, status: 'Outstanding' } });
      return detail.receivable;
    });
    const receivablePath = `/receivables/${receivable.id}`;

    await test.step('12. Thu tiền: a partial payment, a customer query, then the final payment (5.5 Double submit, Race condition)', async () => {
      await accountantPage.getByRole('link', { name: 'Xem chi tiết Công nợ' }).click();
      await accountantPage.getByRole('button', { name: 'Ghi nhận thanh toán', exact: true }).click();
      const form = accountantPage.getByRole('dialog');
      await form.locator('[name=amount]').fill('15.000.000');
      await form.locator('[name=documentNumber]').fill(`UNC-${taxCode}-1`);
      await form.locator('input[type=file]').setInputFiles(pdfFile('uy-nhiem-chi.pdf'));
      const partial = await responseOf(accountantPage, 'POST', `${receivablePath}/payments`, () => form.getByRole('button', { name: 'Lưu', exact: true }).click());
      expect(partial.status()).toBe(201);
      expect((await partial.json()).receivable).toMatchObject({ paidAmount: 15_000_000, remainingAmount: 25_100_000, status: 'PartiallyPaid' });

      const page = await desk.signInPortal(email, portalPassword);
      await page.goto(`/cong-khach-hang/cong-no/${receivable.id}`);
      await expect(page.getByText('25.100.000', { exact: false }).first()).toBeVisible();
      await desk.attachPage(page, '06-cong-no-tren-cong-khach-hang');
      await call(request, 'GET', `/customer-portal/receivables/${receivable.id}`, 404, { token: otherPortal });
      const query = await call(request, 'POST', '/customer-portal/receivables/reconciliation-requests', 201, {
        token: portal, multipart: { receivableId: receivable.id, content: 'Đề nghị xác nhận đã nhận khoản 15.000.000 đồng.', files: pdfFile('chung-tu.pdf') },
      });
      expect(query.requestCode).toMatch(/^YC-\d{4}-\d{4}$/);
      await call(request, 'POST', `/receivable-reconciliations/${query.id}/respond`, 200, {
        token: accountant, multipart: { status: 'Resolved', message: 'Đã nhận đủ khoản này.', resolutionResult: 'Khớp số liệu' },
      });

      // Hai người cùng ghi nhận khoản còn lại: chỉ một khoản được ghi. Gửi lại đúng khoản đó không ghi thêm.
      const payment = { amount: '25100000', paidAt: isoDay(0), method: 'BankTransfer', documentNumber: `UNC-${taxCode}-2` };
      const attempts = [accountant, otherAccountant].map((token) => ({ token, key: randomUUID(), multipart: payment }));
      const race = await Promise.all(attempts.map((attempt) => send(request, 'POST', `${receivablePath}/payments`, attempt)));
      expect(statuses(race)).toEqual([201, 400]);
      await call(request, 'POST', `${receivablePath}/payments`, 200, attempts[race.findIndex((res) => res.status === 201)]);
      const settled = await call(request, 'GET', receivablePath, 200, { token: accountant });
      expect(settled).toMatchObject({ paidAmount: 40_100_000, remainingAmount: 0, status: 'Settled' });
      expect(settled.payments).toHaveLength(2);
      await accountantPage.reload();
      await expect(accountantPage.getByRole('button', { name: 'Ghi nhận thanh toán', exact: true })).toHaveCount(0);
      await desk.attachPage(accountantPage, '07-da-thu-du');
    });

    await test.step('13. Cổng khách hàng và nhật ký: the customer sees the whole chain, another customer sees none of it', async () => {
      for (const path of [`/contracts/${contract.id}`, `/production-periods/${periodId}`, `/payment-sheets/${sheet.id}`, `/receivables/${receivable.id}`]) {
        await call(request, 'GET', `/customer-portal${path}`, 200, { token: portal });
        await call(request, 'GET', `/customer-portal${path}`, 404, { token: otherPortal });
      }
      const own = await call(request, 'GET', `/customer-portal/payment-sheets/${sheet.id}`, 200, { token: portal });
      expect(own.lines.map((line) => line.unitPrice).sort()).toEqual([1_250_000, 2_000_000]);
      const portalContract = await call(request, 'GET', `/customer-portal/contracts/${contract.id}`, 200, { token: portal });
      expect(portalContract.addenda.map((item) => item.code)).toContain(addendum.code);

      const logsOf = async (entityCode) => (await call(request, 'GET', '/audit-logs', 200, { token: admin, params: { entityCode, pageSize: 100 } })).items;
      // Hai lượt ký không có dòng nào trên Hợp đồng: ký xong không đổi trạng thái Hợp đồng (ADR 0003, ADR 0013).
      const contractLogs = (await logsOf(contract.code)).filter((item) => item.entityId === contract.id && item.entityType === 'Contract');
      expect(contractLogs.map((item) => item.action).sort()).toEqual(['ActivateContract', 'ApplyAddendum', 'CreateContract']);
      const items = await logsOf(sheet.code);
      // Mỗi mốc chỉ ghi một lần, kể cả các thao tác đã gửi trùng ở trên.
      const count = (action) => items.filter((item) => item.action === action).length;
      expect(['CreatePaymentSheet', 'InitiateElectronicSigning', 'PublishPaymentSheet', 'RecordCustomerPayment'].map(count)).toEqual([1, 1, 1, 2]);
    });
  } finally {
    await desk.close();
  }
});
