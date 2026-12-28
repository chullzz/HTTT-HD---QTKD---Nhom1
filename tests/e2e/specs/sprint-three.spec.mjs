import { readFileSync } from 'node:fs';
import { test, expect } from '@playwright/test';
import { call, decide, findPending, login, password } from '../support/api.mjs';

const portalPassword = 'Khachhang@123';
const customerEmail = 'portal@tancang-demo.vn';
const contractCode = 'HD-2025-0006';
const contractPdf = readFileSync(new URL('../fixtures/contract.pdf', import.meta.url));
const pdfFile = { name: 'phu-luc.pdf', mimeType: 'application/pdf', buffer: contractPdf };

const DAY = 86_400_000;
const isoDay = (time) => new Date(time).toISOString().slice(0, 10);
const addDays = (iso, days) => isoDay(Date.parse(iso) + days * DAY);
const toDmy = (iso) => iso.split('-').reverse().join('/');
const parentTerms = ({ status, startDate, endDate, value, paymentTerms, serviceTerms, version, contentVersion }) =>
  ({ status, startDate, endDate, value, paymentTerms, serviceTerms, version, contentVersion });

async function portalLogin(request, email) {
  return (await call(request, 'POST', '/customer-portal/auth/login', 200, { data: { email, password: portalPassword } })).accessToken;
}

test('Sprint 3: workflow version, addendum, production period, approval engine and two-party signing', async ({ request, browser }, testInfo) => {
  test.setTimeout(240_000);
  const contexts = [];
  const attachPage = async (page, name) => testInfo.attach(name, { body: await page.screenshot({ fullPage: true }), contentType: 'image/png' });
  const openPage = async () => {
    const context = await browser.newContext();
    contexts.push(context);
    return context.newPage();
  };
  const signIn = async (username) => {
    const page = await openPage();
    await page.goto('/');
    await page.getByPlaceholder('admin hoặc minhanh@abc.local').fill(username);
    await page.locator('input[type=password]').fill(password);
    await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click();
    await expect(page.getByPlaceholder('admin hoặc minhanh@abc.local')).toHaveCount(0);
    return page;
  };
  const signInPortal = async () => {
    const page = await openPage();
    await page.goto('/cong-khach-hang/dang-nhap');
    await page.getByPlaceholder('doanh-nghiep@example.com').fill(customerEmail);
    await page.locator('input[type=password]').fill(portalPassword);
    await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click();
    await expect(page).not.toHaveURL(/dang-nhap/);
    return page;
  };

  const [admin, sales, otherSales, salesHead, legal, legalPeer, riskApproverToken, director, operator, operationsHead, accountant] = await Promise.all(
    ['admin', 'minhanh', 'vanbinh', 'thuha', 'quocminh', 'thitrang', 'hainam', 'duchung', 'minhhoang', 'quanghuy', 'thuhuong'].map((user) => login(request, user)));
  const [customer, otherCustomer] = await Promise.all(
    [customerEmail, 'portal@haian-demo.vn'].map((email) => portalLogin(request, email)));

  const { contracts } = await call(request, 'GET', '/production-volumes/lookups', 200, { token: operator });
  const seedContract = contracts.find((item) => item.code === contractCode);
  expect(seedContract, 'Run the backend in Development with the business seed enabled').toBeDefined();
  const parentPath = `/contracts/${seedContract.id}`;
  const parentBefore = await call(request, 'GET', parentPath, 200, { token: sales });
  const expectParentUnchanged = async () =>
    expect(parentTerms(await call(request, 'GET', parentPath, 200, { token: sales }))).toEqual(parentTerms(parentBefore));

  const effectiveDate = isoDay(Date.now() + 7 * DAY);
  const newEndDate = addDays(parentBefore.endDate, 365);
  const newPaymentTerms = 'Thanh toán trong 10 ngày kể từ ngày phát hành Bảng thanh toán.';

  try {
    // Phụ lục này gửi duyệt trước khi đổi quy trình, dùng để kiểm tra Hồ sơ đang duyệt giữ phiên bản cũ.
    const earlier = await test.step('PB-27: submit an addendum under the workflow version in use', async () => {
      const created = await call(request, 'POST', `${parentPath}/addenda`, 201, {
        token: sales, multipart: { changeTypes: 'PaymentTerms', content: 'Phụ lục gửi trước khi đổi quy trình', effectiveDate, newPaymentTerms, files: pdfFile },
      });
      await call(request, 'POST', `/contracts/${created.id}/submit`, 200, { token: sales });
      const { instanceId } = await findPending(request, legal, created.id);
      const { currentRound } = await call(request, 'GET', `/approvals/${instanceId}`, 200, { token: legal });
      return { ...created, instanceId, workflowVersion: currentRound.workflowVersionNumber, steps: currentRound.steps.map((step) => step.name) };
    });

    const workflow = await test.step('PB-14 to PB-16, PB-22: build and activate a new addendum workflow version', async () => {
      const page = await signIn('admin');
      await page.goto('/quy-trinh-phe-duyet');
      await page.getByRole('combobox').first().selectOption('Addendum');
      await page.getByRole('button', { name: 'Tạo phiên bản mới', exact: true }).click();
      const editor = page.getByRole('dialog');
      await editor.getByLabel('Tên quy trình *').fill('Phụ lục có bước rà soát rủi ro');
      await editor.getByRole('combobox').selectOption({ label: 'Tạo trống' });
      const createdResponse = page.waitForResponse((res) => res.url().endsWith('/api/v1/workflows') && res.request().method() === 'POST');
      await editor.getByRole('button', { name: 'Lưu', exact: true }).click();
      const response = await createdResponse;
      expect(response.status()).toBe(201);
      const created = await response.json();

      const { users } = await call(request, 'GET', '/workflows/approver-options', 200, { token: admin });
      const riskApprover = users.find((user) => user.fullName === 'Đỗ Hải Nam');
      expect(riskApprover, 'Seeded risk approver').toBeDefined();
      // Người rà soát ở bước 2 không được nằm trong bước 1: API quyết định không nhận mã bước nên thao tác trễ sẽ tính cho bước kế tiếp
      // (lỗi L1 trong docs/testing/sprint-3/task-73-ket-qua.md).
      let version = created.version;
      for (const step of [
        { name: 'Pháp chế', approverRoleCode: 'NV_PHAP_CHE' },
        { name: 'Rà soát rủi ro', approverUserId: riskApprover.id },
        { name: 'Ban Giám đốc', approverRoleCode: 'GIAM_DOC' },
      ]) {
        version = (await call(request, 'POST', `/workflows/${created.id}/steps`, 200, { token: admin, data: { ...step, version } })).version;
      }

      await page.reload();
      await page.getByRole('combobox').first().selectOption('Addendum');
      await page.getByRole('button', { name: `v${created.versionNumber}`, exact: true }).click();
      await page.getByRole('button', { name: 'Kích hoạt', exact: true }).click();
      const dialog = page.getByRole('dialog');
      await expect(dialog.getByText('Phiên bản đang áp dụng')).toBeVisible();
      await expect(dialog.getByText('Bước 2: Rà soát rủi ro', { exact: false }).last()).toBeVisible();
      await attachPage(page, '01-kich-hoat-quy-trinh');
      const activated = page.waitForResponse((res) => res.url().endsWith(`/workflows/${created.id}/activate`));
      await dialog.getByRole('button', { name: 'Xác nhận kích hoạt' }).click();
      expect((await activated).status()).toBe(200);

      const versions = await call(request, 'GET', '/workflows?documentType=Addendum', 200, { token: admin });
      expect(versions.filter((item) => item.status === 'Active').map((item) => item.id)).toEqual([created.id]);
      await call(request, 'POST', `/workflows/${created.id}/steps`, 409, { token: admin, data: { name: 'Bước chèn thêm', approverRoleCode: 'GIAM_DOC', version } });
      return created;
    });

    await test.step('PB-22, PB-29: the running addendum keeps its old version and a rejection leaves the contract unchanged', async () => {
      const { currentRound } = await call(request, 'GET', `/approvals/${earlier.instanceId}`, 200, { token: legal });
      expect(currentRound.workflowVersionNumber).toBe(earlier.workflowVersion);
      expect(currentRound.steps.map((step) => step.name)).toEqual(earlier.steps);
      const decision = `/approvals/${earlier.instanceId}/decision`;
      await call(request, 'POST', decision, 400, { token: legal, data: { decision: 'Reject', reason: ' ' } });
      await call(request, 'POST', decision, 204, { token: legal, data: { decision: 'Reject', reason: 'Thời hạn thanh toán chưa thống nhất' } });
      expect((await call(request, 'GET', `/contracts/${earlier.id}`, 200, { token: sales })).status).toBe('Rejected');
      await expectParentUnchanged();
    });

    const { addendum, salesPage } = await test.step('PB-27: create an addendum from the active contract', async () => {
      const page = await signIn('minhanh');
      await page.goto(`/hop-dong/${seedContract.id}`);
      await page.getByRole('button', { name: 'Tạo phụ lục', exact: true }).click();
      await page.getByRole('checkbox', { name: 'Thời hạn' }).check();
      await page.getByRole('checkbox', { name: 'Điều khoản thanh toán' }).check();
      // Nhãn của ô nhiều dòng chưa gắn với ô nhập (không có htmlFor), nên chọn ô đứng ngay sau nhãn.
      const textarea = (label) => page.locator('label').filter({ hasText: label }).locator('xpath=following::textarea[1]');
      await textarea(/^Nội dung thay đổi/).fill('Gia hạn một năm và rút ngắn thời hạn thanh toán.');
      await textarea(/^Điều khoản thanh toán mới/).fill(newPaymentTerms);
      await page.getByRole('textbox', { name: /^Ngày hiệu lực/ }).fill(toDmy(effectiveDate));
      await page.getByRole('textbox', { name: /^Ngày kết thúc mới/ }).fill(toDmy(newEndDate));
      await page.locator('input[type=file]').setInputFiles(pdfFile);
      const saved = page.waitForResponse((res) => res.url().endsWith(`${parentPath}/addenda`) && res.request().method() === 'POST');
      await page.getByRole('button', { name: 'Lưu nháp', exact: true }).click();
      const response = await saved;
      expect(response.status()).toBe(201);
      const created = await response.json();
      expect(created).toMatchObject({ status: 'Draft', isAddendum: true, startDate: effectiveDate, endDate: newEndDate });
      expect([...created.changeTypes].sort()).toEqual(['PaymentTerms', 'Term']);
      await expectParentUnchanged();
      return { addendum: created, salesPage: page };
    });
    const addendumPath = `/contracts/${addendum.id}`;

    const period = await test.step('PB-35: record production for the same contract', async () => {
      // Mỗi lượt chạy dùng một ngày còn trống trước các kỳ mẫu, để chạy lại được trên cùng database.
      const periods = (await call(request, 'GET', '/production-periods', 200, { token: operator })).filter((item) => item.contractId === seedContract.id);
      const firstSeedDay = periods.filter((item) => item.periodName.startsWith('Kỳ sản lượng')).map((item) => item.periodStart).sort()[0];
      const used = new Set(periods.map((item) => item.periodStart));
      let day = parentBefore.startDate;
      while (used.has(day)) day = addDays(day, 1);
      expect(day < firstSeedDay, 'No free day left before the seeded periods: recreate the E2E database').toBe(true);

      const { services } = await call(request, 'GET', '/production-periods/context', 200, {
        token: operator, params: { contractId: seedContract.id, periodStart: day, periodEnd: day },
      });
      const volume = { contractId: seedContract.id, periodStart: day, periodEnd: day, periodName: `Kỳ E2E ${day}`,
        serviceId: services[0].id, occurrenceDate: day, quantity: '24', documentNumber: `PXK-${day}`, documentDate: day };
      await call(request, 'POST', '/production-volumes', 403, { token: sales, multipart: volume });
      const beforeContract = addDays(parentBefore.startDate, -1);
      await call(request, 'POST', '/production-volumes', 400, {
        token: operator, multipart: { ...volume, periodStart: beforeContract, periodEnd: beforeContract, occurrenceDate: beforeContract },
      });
      const recorded = await call(request, 'POST', '/production-volumes', 201, {
        token: operator, multipart: { ...volume, files: { ...pdfFile, name: 'phieu-xuat-kho.pdf' } },
      });
      const { periodId } = await call(request, 'GET', '/production-periods/context', 200, {
        token: operator, params: { contractId: seedContract.id, periodStart: day, periodEnd: day },
      });
      return { id: periodId, name: volume.periodName, volumeId: recorded.volume.id };
    });

    await test.step('PB-38, PB-39, PB-54: the customer agrees, then Operations locks the period', async () => {
      const periodPath = `/production-periods/${period.id}`;
      const preview = { token: accountant, data: { customerId: parentBefore.customer.id, contractId: seedContract.id, periodId: period.id } };
      await call(request, 'POST', `${periodPath}/lock`, 409, { token: operationsHead });
      expect((await call(request, 'POST', '/payment-sheets/preview', 400, preview)).title).toContain('chưa được khóa kỳ');
      const sent = await call(request, 'POST', `${periodPath}/reconcile`, 200, { token: operator, data: { dueAt: new Date(Date.now() + 5 * DAY).toISOString() } });
      expect(sent.statement.reconciliationStatus).toBe('PendingCustomerReconciliation');

      const page = await signInPortal();
      await page.goto(`/cong-khach-hang/ho-so-cho-xu-ly/ProductionPeriod/${period.id}`);
      await page.getByRole('button', { name: 'Xác nhận bảng kê', exact: true }).click();
      const confirmed = page.waitForResponse((res) => res.url().endsWith(`/ProductionPeriod/${period.id}/confirm`));
      await page.getByRole('dialog').getByRole('button', { name: 'Xác nhận bảng kê', exact: true }).click();
      expect((await confirmed).status()).toBe(200);

      await call(request, 'POST', `${periodPath}/lock`, 403, { token: operator });
      const operationsPage = await signIn('quanghuy');
      await operationsPage.goto('/doi-soat-san-luong');
      // Trang tự chọn kỳ đầu danh sách; phản hồi về muộn của kỳ đó sẽ ghi đè kỳ vừa chọn (lỗi L2).
      await operationsPage.waitForLoadState('networkidle');
      await operationsPage.getByText(period.name, { exact: true }).first().click();
      await operationsPage.getByRole('button', { name: 'Khóa kỳ sản lượng', exact: true }).click();
      const locked = operationsPage.waitForResponse((res) => res.url().endsWith(`${periodPath}/lock`));
      await operationsPage.getByRole('button', { name: 'Xác nhận khóa kỳ', exact: true }).click();
      const response = await locked;
      expect(response.status()).toBe(200);
      const result = await response.json();
      expect(result.statement).toMatchObject({ isLocked: true, reconciliationStatus: 'Agreed' });
      expect(result.notifiedCount, 'Accounting staff notified').toBeGreaterThan(0);
      await expect(operationsPage.getByRole('dialog')).toHaveCount(0);
      await attachPage(operationsPage, '02-khoa-ky-san-luong');
      await call(request, 'PUT', `/production-volumes/${period.volumeId}`, 409, {
        token: operator, multipart: { quantity: '25', documentNumber: 'PXK-SUA', adjustmentReason: 'Sửa sau khóa kỳ' },
      });
      await call(request, 'POST', '/payment-sheets/preview', 200, preview);
    });

    await test.step('PB-12, PB-29, PB-30: run the addendum through the new workflow', async () => {
      const { directorCandidates } = await call(request, 'GET', `/signing/contracts/${addendum.id}/preview`, 200, { token: sales });
      await call(request, 'POST', `/signing/contracts/${addendum.id}/send`, 409, {
        token: sales, data: { expectedVersion: addendum.version, directorUserId: directorCandidates[0].userId, customerSignerName: 'Lê Hoàng Nam', customerSignerEmail: customerEmail },
      });
      await call(request, 'POST', `${addendumPath}/submit`, 200, { token: sales });
      const { instanceId } = await findPending(request, legal, addendum.id);
      const decision = `/approvals/${instanceId}/decision`;
      const approve = { decision: 'Approve' };
      expect(await findPending(request, director, addendum.id)).toBeUndefined();
      await call(request, 'POST', decision, 403, { token: sales, data: approve });
      await call(request, 'POST', decision, 403, { token: director, data: approve });

      const legalPage = await signIn('quocminh');
      await legalPage.goto(`/ho-so-cho-duyet/${instanceId}`);
      await expect(legalPage.getByText(`Quy trình v${workflow.versionNumber}`, { exact: false })).toBeVisible();
      await expect(legalPage.getByText('So sánh với hồ sơ gốc')).toBeVisible();
      await expect(legalPage.getByText('Thay đổi', { exact: true })).toHaveCount(2);
      await attachPage(legalPage, '03-phap-che-so-sanh-phu-luc');

      // Hai Nhân viên Pháp chế cùng xử lý bước đầu: chỉ người đầu tiên được ghi nhận.
      const race = await Promise.all([legal, legalPeer].map((token) => request.post(`/api/v1${decision}`, {
        headers: { Authorization: `Bearer ${token}` }, data: approve,
      })));
      expect(race.map((res) => res.status()).sort()).toEqual([204, 409]);
      const late = race.find((res) => res.status() === 409);
      expect((await late.json()).detail).toMatch(/đã được xử lý/);

      await call(request, 'POST', decision, 409, { token: legal, data: approve });
      await decide(request, riskApproverToken, addendum.id, 'Approve', 'Rủi ro chấp nhận được');

      const directorPage = await signIn('duchung');
      await directorPage.goto(`/ho-so-cho-duyet/${instanceId}`);
      await directorPage.getByRole('button', { name: 'Đồng ý', exact: true }).click();
      const approved = directorPage.waitForResponse((res) => res.url().endsWith(decision));
      await directorPage.getByRole('button', { name: 'Xác nhận Đồng ý', exact: true }).click();
      expect((await approved).status()).toBe(204);
      expect((await call(request, 'GET', addendumPath, 200, { token: sales })).status).toBe('Approved');
      await expectParentUnchanged();
    });

    const addendumStatus = async () => (await call(request, 'GET', addendumPath, 200, { token: sales })).status;
    const sessionOf = (id) => call(request, 'GET', `/signing-sessions/${id}`, 200, { token: sales });
    const waitUntilSigning = (id) => expect.poll(async () => (await sessionOf(id)).status, { timeout: 40_000 }).toBe('Signing');
    // Dịch vụ ký mô phỏng mở ở tab riêng; Ban Giám đốc xác thực ở đó rồi kết quả về qua callback.
    const directorSigns = async (sessionId, screenshot) => {
      const page = await signIn('duchung');
      const pdf = page.waitForResponse((res) => res.url().endsWith(`/signing-sessions/${sessionId}/pdf`));
      await page.goto(`/ky-dien-tu/${sessionId}`);
      expect((await pdf).status()).toBe(200);
      await page.getByRole('checkbox').check();
      if (screenshot) await attachPage(page, screenshot);
      const popupEvent = page.waitForEvent('popup');
      await page.getByRole('button', { name: 'Xác nhận và chuyển sang ký điện tử' }).click();
      const popup = await popupEvent;
      await popup.getByRole('button', { name: /^Xác thực chữ ký số/ }).click();
      await expect(popup.getByText('Đã gửi callback kết quả', { exact: false })).toBeVisible();
      const { signRounds } = await sessionOf(sessionId);
      expect(signRounds[0]).toMatchObject({ party: 'Director', status: 'Signed', signedAtUtc: expect.any(String) });
    };

    const declined = await test.step('PB-18, PB-19, PB-62: send for signing, the Director signs and the customer declines', async () => {
      await salesPage.goto(`/hop-dong/${addendum.id}`);
      await salesPage.getByRole('button', { name: 'Gửi ký điện tử', exact: true }).click();
      const sent = salesPage.waitForResponse((res) => res.url().endsWith(`/signing/contracts/${addendum.id}/send`));
      await salesPage.getByRole('button', { name: 'Xác nhận gửi ký', exact: true }).click();
      const response = await sent;
      expect(response.ok()).toBe(true);
      const { session } = await response.json();
      expect(await addendumStatus()).toBe('Approved');
      await waitUntilSigning(session.id);

      const { pdfHash, documentVersion } = await sessionOf(session.id);
      const signature = { documentHash: pdfHash, documentVersion, hasReviewedDocument: true, signatureMethod: 'stamp' };
      for (const token of [sales, salesHead]) {
        await call(request, 'POST', `/signing-sessions/${session.id}/sign`, 403, { token, data: signature });
      }
      const portalSession = `/customer-portal/signing-sessions/${session.id}`;
      await call(request, 'GET', portalSession, 403, { token: otherCustomer });
      await directorSigns(session.id, '04-ban-giam-doc-ky');

      await call(request, 'POST', `${portalSession}/decline`, 400, { token: customer, data: { reason: '' } });
      const result = await call(request, 'POST', `${portalSession}/decline`, 200, { token: customer, data: { reason: 'Cần đổi người đại diện ký' } });
      expect(result).toMatchObject({ status: 'Cancelled', failureReason: 'Cần đổi người đại diện ký' });
      await call(request, 'POST', `${portalSession}/decline`, 409, { token: customer, data: { reason: 'Từ chối lần nữa' } });
      expect(await addendumStatus()).toBe('Approved');
      expect(await call(request, 'GET', `/signing/contracts/${addendum.id}/preview`, 200, { token: sales })).toMatchObject({ canSend: true });
      return session;
    });

    const resent = await test.step('PB-20: resend with another customer signer, cancel, then resend to the right one', async () => {
      const directorRound = declined.rounds.find((round) => round.party === 'Director');
      const rounds = (signerName, signerEmail) => ({ signRounds: [
        { order: 1, party: 'Director', signerUserId: directorRound.signerUserId },
        { order: 2, party: 'Customer', signerName, signerEmail },
      ] });
      await call(request, 'POST', `/signing-sessions/${declined.id}/resend`, 403, { token: otherSales, data: {} });
      const wrong = await call(request, 'POST', `/signing-sessions/${declined.id}/resend`, 201, {
        token: sales, data: rounds('Nguyễn Văn Hải', 'nam.le@tancang-demo.vn'),
      });
      expect(wrong.session.signRounds[1].signerEmail).toBe('nam.le@tancang-demo.vn');
      await waitUntilSigning(wrong.session.id);
      await call(request, 'POST', `/signing-sessions/${wrong.session.id}/cancel`, 400, { token: sales, data: { reason: '' } });
      await call(request, 'POST', `/signing-sessions/${wrong.session.id}/cancel`, 200, { token: sales, data: { reason: 'Chọn nhầm người ký' } });
      const right = await call(request, 'POST', `/signing-sessions/${wrong.session.id}/resend`, 201, {
        token: sales, data: rounds('Lê Hoàng Nam', customerEmail),
      });
      expect(right.previousSessionId).toBe(wrong.session.id);
      expect(await addendumStatus()).toBe('Approved');
      await waitUntilSigning(right.session.id);
      await directorSigns(right.session.id);
      return right.session;
    });

    await test.step('PB-53, PB-61: the customer reviews and signs on the portal', async () => {
      const pending = await call(request, 'GET', '/customer-portal/pending-documents', 200, { token: customer });
      expect(pending.items.find((item) => item.documentId === addendum.id)).toMatchObject({
        documentType: 'Addendum', documentCode: addendum.code, status: 'WaitingCustomerSign', signingSessionId: resent.id,
      });
      const others = await call(request, 'GET', '/customer-portal/pending-documents', 200, { token: otherCustomer });
      expect(others.items.some((item) => item.documentId === addendum.id)).toBe(false);

      const page = await signInPortal();
      await page.goto(`/cong-khach-hang/ho-so-cho-xu-ly/Addendum/${addendum.id}`);
      const pdf = page.waitForResponse((res) => res.url().endsWith(`/signing-sessions/${resent.id}/pdf`));
      await page.getByRole('button', { name: 'Mở trang ký điện tử' }).click();
      expect((await pdf).status()).toBe(200);
      const otpResponse = page.waitForResponse((res) => res.url().endsWith(`/${resent.id}/otp`));
      await page.getByRole('button', { name: 'Gửi mã OTP', exact: true }).click();
      const { devOtpCode } = await (await otpResponse).json();
      const sign = page.getByRole('button', { name: 'Xác nhận ký điện tử', exact: true });
      await expect(sign).toBeDisabled();
      await page.getByRole('checkbox').check();
      const submit = async (code) => {
        await page.getByLabel(/^Mã xác thực OTP/).fill(code);
        const signed = page.waitForResponse((res) => res.url().endsWith(`/${resent.id}/sign`));
        await sign.click();
        return (await signed).status();
      };
      expect(await submit(devOtpCode === '000000' ? '111111' : '000000')).toBe(400);
      expect((await sessionOf(resent.id)).status).toBe('Signing');
      expect(await submit(devOtpCode)).toBe(200);
      await expect(page.getByText('Phiên ký đã hoàn tất', { exact: true })).toBeVisible();
      await attachPage(page, '05-khach-hang-ky-xong');

      const finished = await sessionOf(resent.id);
      expect(finished).toMatchObject({ status: 'Signed', documentStatus: 'Approved' });
      expect(finished.signRounds.map((round) => round.status)).toEqual(['Signed', 'Signed']);
      expect(finished.signRounds[1].signedAtUtc).toEqual(expect.any(String));
      expect(await addendumStatus()).toBe('Approved');
      await call(request, 'POST', `/signing-sessions/${resent.id}/resend`, 409, { token: sales, data: {} });
    });

    await test.step('PB-56, PB-57: the customer sees the addendum under its contract and requests another change', async () => {
      const detail = await call(request, 'GET', `/customer-portal${parentPath}`, 200, { token: customer });
      expect(detail.addenda.map((item) => item.code)).toContain(addendum.code);
      await call(request, 'GET', `/customer-portal${parentPath}`, 404, { token: otherCustomer });
      const change = await call(request, 'POST', `/customer-portal${parentPath}/change-requests`, 201, {
        token: customer, data: { content: 'Bổ sung dịch vụ lưu kho lạnh', reason: 'Tăng sản lượng hàng đông lạnh' },
      });
      expect(change.requestCode).toMatch(/^YC-\d{4}-\d{4}$/);
      await expectParentUnchanged();
    });

    await test.step('PB-21: an active contract is never deleted and an expired one cannot be cancelled', async () => {
      await call(request, 'DELETE', parentPath, 405, { token: sales });
      await call(request, 'POST', `${parentPath}/cancel`, 400, { token: sales, data: { reason: '', version: parentBefore.version } });
      const expired = (await call(request, 'GET', '/contracts', 200, { token: sales })).find((item) => item.code === 'HD-2025-0007');
      expect(expired, 'Seeded expired contract').toBeDefined();
      const { version } = await call(request, 'GET', `/contracts/${expired.id}`, 200, { token: sales });
      await call(request, 'POST', `/contracts/${expired.id}/cancel`, 409, { token: sales, data: { reason: 'Thử hủy', version } });
    });
  } finally {
    await Promise.all(contexts.map((context) => context.close()));
  }
});
