import { test, expect } from '@playwright/test';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { execFileSync } from 'node:child_process';

const users = {
  owner: '9a7e3c51-2d4b-4f6a-8c1e-000000000001',
  otherOwner: '9a7e3c51-2d4b-4f6a-8c1e-000000000002',
  legal: '9a7e3c51-2d4b-4f6a-8c1e-000000000004',
  director: '9a7e3c51-2d4b-4f6a-8c1e-000000000006',
};
const pdfPath = new URL('../fixtures/contract.pdf', import.meta.url);
const evidenceDir = resolve(process.env.E2E_EVIDENCE_DIR || 'test-results/evidence');
const runId = Date.now().toString();
const evidence = {
  sourceCommit: process.env.E2E_SOURCE_COMMIT || execFileSync('git', ['rev-parse', 'origin/main'], { encoding: 'utf8' }).trim(),
  runId,
  startedAtUtc: new Date().toISOString(),
  baseURL: process.env.E2E_BASE_URL || 'http://127.0.0.1:3000',
  scenarios: [],
  checks: [],
};
let customerSequence = 0;

function headers(user = users.owner) {
  return { 'X-Dev-User': user };
}

function queryDatabase(sql) {
  const database = new URL(process.env.E2E_DATABASE_URL);
  if (!database.pathname.endsWith('_e2e')) throw new Error('E2E_DATABASE_URL must select a dedicated database ending in _e2e.');
  return execFileSync('psql', [
    '-X', '-v', 'ON_ERROR_STOP=1', '-At',
    '-h', database.hostname, '-p', database.port || '5432',
    '-U', decodeURIComponent(database.username), '-d', database.pathname.slice(1), '-c', sql,
  ], { encoding: 'utf8', env: { ...process.env, PGPASSWORD: decodeURIComponent(database.password) } }).trim();
}

async function getJson(request, path, user = users.owner) {
  const response = await request.get(path, { headers: headers(user) });
  expect(response.status(), await response.text()).toBe(200);
  return response.json();
}

async function screenshot(page, name) {
  mkdirSync(evidenceDir, { recursive: true });
  await page.screenshot({ path: resolve(evidenceDir, `${name}.png`), fullPage: true });
}

async function switchUser(page, user, path = '/ho-so-cho-duyet') {
  await page.goto(path);
  const select = page.getByLabel('Đang đóng vai (chỉ môi trường dev)');
  await expect(select).toContainText('Nguyễn Minh Anh');
  if (await select.inputValue() !== user) {
    await Promise.all([
      page.waitForNavigation({ waitUntil: 'domcontentloaded' }),
      select.selectOption(user),
    ]);
  }
  await expect(page.getByLabel('Đang đóng vai (chỉ môi trường dev)')).toHaveValue(user);
}

async function fillCustomer(page, taxCode, name) {
  await page.getByLabel(/Tên khách hàng/).fill(name);
  await page.getByLabel(/Mã số thuế/).fill(taxCode);
  await page.getByLabel(/Địa chỉ/).fill('Số 13, đường Cảng ABC, TP. Hồ Chí Minh');
  await page.getByLabel(/Người đại diện/).fill('Nguyễn Thanh Sơn');
  await page.getByLabel(/Người liên hệ/).fill('Lê Minh Châu');
  await page.getByLabel(/Số điện thoại/).fill('0901234567');
  await page.getByLabel(/Email/).fill('demo-task13@example.test');
}

async function saveCustomer(page) {
  const responsePromise = page.waitForResponse(response => response.url().endsWith('/api/v1/customers') && response.request().method() === 'POST');
  await page.getByRole('button', { name: 'Lưu khách hàng', exact: true }).click();
  const response = await responsePromise;
  expect(response.status(), await response.text()).toBe(201);
  const customer = await response.json();
  await expect(page.getByText('Đã tạo hồ sơ khách hàng', { exact: true })).toBeVisible();
  expect(customer.code).toMatch(/^KH-\d{4}-\d{4,}$/);
  expect(customer.address).toBe('Số 13, đường Cảng ABC, TP. Hồ Chí Minh');
  expect(customer.representative).toBe('Nguyễn Thanh Sơn');
  expect(customer.contactPerson).toBe('Lê Minh Châu');
  expect(customer.phone).toBe('0901234567');
  expect(customer.email).toBe('demo-task13@example.test');
  expect(customer.createdBy.id).toBe(users.owner);
  return customer;
}

async function createCustomer(page, label, validateEmpty = false) {
  await switchUser(page, users.owner, '/khach-hang');
  if (validateEmpty) {
    await page.getByRole('button', { name: 'Lưu khách hàng', exact: true }).click();
    await expect(page.getByText('Vui lòng nhập tên khách hàng.', { exact: true })).toBeVisible();
    await expect(page.getByText('Vui lòng nhập mã số thuế.', { exact: true })).toBeVisible();
    await expect(page.getByText('Vui lòng nhập người đại diện.', { exact: true })).toBeVisible();
    await screenshot(page, 'customer-required-fields');
  }
  const taxCode = String(9900000000 + (Number(runId.slice(-7)) + ++customerSequence) % 10000000);
  const name = `Công ty TASK13 ${label} ${runId}`;
  await fillCustomer(page, taxCode, name);
  const customer = await saveCustomer(page);
  expect(customer.name).toBe(name);
  expect(customer.taxCode).toBe(taxCode);
  return customer;
}

async function createContract(page, customer, label, { invalidDates = false, upload = true } = {}) {
  await page.getByRole('button', { name: 'Tạo hợp đồng', exact: true }).click();
  await expect(page.getByLabel(/Tên hợp đồng/)).toBeVisible();
  await page.getByLabel(/Tên hợp đồng/).fill(`TASK13 ${label} ${runId}`);
  await page.getByLabel(/Ngày bắt đầu/).fill('01/12/2026');
  await page.getByLabel(/Ngày kết thúc/).fill(invalidDates ? '01/11/2026' : '30/11/2027');
  await page.getByLabel(/Giá trị hợp đồng/).fill('2400000000');
  await page.locator('main textarea').nth(0).fill('Thanh toán chuyển khoản trong vòng 30 ngày.');
  await page.locator('main textarea').nth(1).fill('Dịch vụ giao nhận vận tải và lưu kho hàng hóa.');
  if (upload) await page.locator('input[type=file]').setInputFiles(pdfPath.pathname);
  if (invalidDates) {
    await page.getByRole('button', { name: 'Lưu nháp', exact: true }).click();
    await expect(page.getByText('Ngày bắt đầu phải trước hoặc trùng ngày kết thúc.', { exact: true })).toBeVisible();
    await screenshot(page, 'contract-invalid-dates');
    await page.getByLabel(/Ngày kết thúc/).fill('30/11/2027');
  }
  const responsePromise = page.waitForResponse(response => response.url().endsWith('/api/v1/contracts') && response.request().method() === 'POST');
  await page.getByRole('button', { name: 'Lưu nháp', exact: true }).click();
  const response = await responsePromise;
  expect(response.status(), await response.text()).toBe(201);
  const contract = await response.json();
  expect(contract.customer.id).toBe(customer.id);
  expect(contract.status).toBe('Draft');
  expect(contract.value).toBe(2400000000);
  expect(contract.startDate).toBe('2026-12-01');
  expect(contract.endDate).toBe('2027-11-30');
  expect(contract.attachments).toHaveLength(upload ? 1 : 0);
  expect(contract.code).toMatch(/^HD-\d{4}-\d{4,}$/);
  return contract;
}

async function submitContract(page, request, contract) {
  await page.getByRole('button', { name: 'Gửi duyệt', exact: true }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  const responsePromise = page.waitForResponse(response => response.url().endsWith(`/contracts/${contract.id}/submit`));
  await dialog.getByRole('button', { name: 'Xác nhận gửi duyệt', exact: true }).click();
  expect((await responsePromise).status()).toBe(200);
  await expect(page.getByRole('button', { name: 'Gửi duyệt', exact: true })).toBeDisabled();
  const pending = await getJson(request, '/api/v1/approvals/pending', users.legal);
  const matches = pending.filter(item => item.documentId === contract.id);
  expect(matches).toHaveLength(1);
  const saved = await getJson(request, `/api/v1/contracts/${contract.id}`);
  expect(saved.status).toBe('PendingApproval');
  return matches[0].instanceId;
}

async function openPending(page, user, contract) {
  await switchUser(page, user);
  const row = page.getByRole('row').filter({ hasText: contract.code });
  await expect(row).toBeVisible();
  await row.getByRole('button', { name: 'Mở hồ sơ', exact: true }).click();
  await expect(page.locator('main').getByRole('heading', { level: 1 })).toContainText(contract.code);
  for (const name of ['Đồng ý', 'Yêu cầu sửa', 'Từ chối']) {
    await expect(page.getByRole('button', { name, exact: true })).toBeVisible();
  }
}

async function decide(page, action, reason = 'Sai giá') {
  const label = { Approve: 'Đồng ý', RequestRevision: 'Yêu cầu sửa', Reject: 'Từ chối' }[action];
  await page.getByRole('button', { name: label, exact: true }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  const confirm = dialog.getByRole('button', { name: /^Xác nhận/ });
  if (action !== 'Approve') {
    await expect(confirm).toBeDisabled();
    await dialog.locator('textarea').fill('   ');
    await expect(confirm).toBeDisabled();
    await dialog.locator('textarea').fill(reason);
    await expect(confirm).toBeEnabled();
  }
  const responsePromise = page.waitForResponse(response => response.url().endsWith('/decision') && response.request().method() === 'POST');
  await confirm.click();
  const response = await responsePromise;
  expect(response.status()).toBe(204);
  await expect(page.getByText('Chỉ xem', { exact: true })).toBeVisible();
}

test.beforeEach(async ({ page }) => {
  await page.addInitScript(owner => {
    if (!localStorage.getItem('qtkd.devUserId')) localStorage.setItem('qtkd.devUserId', owner);
  }, users.owner);
});

test.afterEach(async ({}, info) => {
  evidence.checks.push({ title: info.title, status: info.status, errors: info.errors.map(error => error.message) });
});

test.afterAll(({ browser }) => {
  evidence.finishedAtUtc = new Date().toISOString();
  evidence.browserVersion = browser.version();
  evidence.nodeVersion = process.version;
  mkdirSync(evidenceDir, { recursive: true });
  writeFileSync(resolve(evidenceDir, 'run.json'), `${JSON.stringify(evidence, null, 2)}\n`);
});

test('PB-04: empty inbox has an explicit message', async ({ page }) => {
  await switchUser(page, users.director);
  await expect(page.getByText('Không có hồ sơ cần xử lý', { exact: true })).toBeVisible();
  await screenshot(page, 'inbox-empty');
});

test('PB-01..06: create, validate, submit, review and approve a real Contract', async ({ page, request }) => {
  const customer = await createCustomer(page, 'Đồng ý', true);
  await screenshot(page, 'customer-created');
  const contract = await createContract(page, customer, 'Đồng ý', { invalidDates: true });
  await screenshot(page, 'contract-draft');
  const instanceId = await submitContract(page, request, contract);

  // Repeated requests use the real API; the database uniqueness guarantee is also covered by backend integration tests.
  const repeated = await Promise.all([1, 2].map(() => request.post(`/api/v1/contracts/${contract.id}/submit`, { headers: headers(), data: {} })));
  for (const response of repeated) expect(response.status()).toBe(200);
  expect(queryDatabase(`SELECT count(*) FROM approval_instances WHERE document_id = '${contract.id}'`)).toBe('1');
  expect((await getJson(request, '/api/v1/approvals/pending', users.legal)).filter(item => item.documentId === contract.id)).toHaveLength(1);
  expect((await getJson(request, '/api/v1/approvals/pending', users.director)).filter(item => item.documentId === contract.id)).toHaveLength(0);

  await openPending(page, users.legal, contract);
  const downloadPromise = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Tải về', exact: true }).click();
  const download = await downloadPromise;
  expect(download.suggestedFilename()).toBe('contract.pdf');
  expect(readFileSync(await download.path()).equals(readFileSync(pdfPath))).toBe(true);
  const detail = await getJson(request, `/api/v1/approvals/${instanceId}`, users.legal);
  expect(JSON.stringify(detail)).not.toMatch(/storagePath|checksumSha256/i);
  await screenshot(page, 'legal-pending');
  await decide(page, 'Approve');

  await switchUser(page, users.owner, `/ho-so-cho-duyet/${instanceId}`);
  await expect(page.getByText('Chỉ xem', { exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Đồng ý', exact: true })).toHaveCount(0);
  await openPending(page, users.director, contract);
  await expect(page.getByText(/Phạm Quốc Minh · Đồng ý/)).toBeVisible();
  const forbidden = await request.post(`/api/v1/approvals/${instanceId}/decision`, { headers: headers(users.otherOwner), data: { decision: 'Approve' } });
  expect(forbidden.status()).toBe(403);
  for (const action of ['RequestRevision', 'Reject']) {
    const noReason = await request.post(`/api/v1/approvals/${instanceId}/decision`, { headers: headers(users.director), data: { decision: action, reason: '   ' } });
    expect(noReason.status()).toBe(400);
  }
  await screenshot(page, 'director-pending');
  await decide(page, 'Approve');
  await page.reload();
  await expect(page.getByText('Chỉ xem', { exact: true })).toBeVisible();
  const saved = await getJson(request, `/api/v1/contracts/${contract.id}`);
  const round = await getJson(request, `/api/v1/approvals/${instanceId}`, users.director);
  expect(saved.status).toBe('Approved');
  expect(round.currentRound.status).toBe('Approved');
  expect(round.currentRound.steps.every(step => step.status === 'Completed')).toBe(true);
  await screenshot(page, 'approved');
  evidence.scenarios.push({ outcome: 'Approved', customer, contractId: contract.id, contractCode: contract.code, instanceId, contractStatus: saved.status, roundStatus: round.currentRound.status });
});

for (const stage of ['legal', 'director']) {
  for (const action of ['RequestRevision', 'Reject']) {
    test(`PB-05/06: ${stage} ${action} requires a reason and persists the result`, async ({ page, request }) => {
      const label = `${stage}-${action}`;
      const customer = await createCustomer(page, label);
      const contract = await createContract(page, customer, label);
      const instanceId = await submitContract(page, request, contract);
      if (stage === 'director') {
        await openPending(page, users.legal, contract);
        await decide(page, 'Approve');
      }
      await openPending(page, users[stage], contract);
      await decide(page, action);
      await page.reload();
      await expect(page.getByText('Chỉ xem', { exact: true })).toBeVisible();
      await expect(page.getByText('Ý kiến: Sai giá', { exact: true })).toBeVisible();
      const expected = action === 'Reject' ? 'Rejected' : 'RevisionRequested';
      const saved = await getJson(request, `/api/v1/contracts/${contract.id}`);
      const detail = await getJson(request, `/api/v1/approvals/${instanceId}`, users[stage]);
      expect(saved.status).toBe(expected);
      expect(saved.owner.id).toBe(users.owner);
      expect(detail.currentRound.status).toBe(expected);
      expect(detail.isActionable).toBe(false);
      if (action === 'Reject') {
        const resubmit = await request.post(`/api/v1/contracts/${contract.id}/submit`, { headers: headers(), data: {} });
        expect(resubmit.status()).toBe(409);
      }
      await screenshot(page, label.toLowerCase());
      evidence.scenarios.push({ outcome: expected, stage, customer, contractId: contract.id, contractCode: contract.code, instanceId, contractStatus: saved.status, roundStatus: detail.currentRound.status });
    });
  }
}

test('PB-01/03: duplicate customer opens the original; missing attachment blocks submission', async ({ page, request }) => {
  const customer = await createCustomer(page, 'Kiểm tra dữ liệu');
  await page.getByRole('button', { name: 'Tạo khách hàng mới', exact: true }).click();
  await fillCustomer(page, customer.taxCode, 'Không ghi đè khách hàng cũ');
  await page.getByRole('button', { name: 'Lưu khách hàng', exact: true }).click();
  await expect(page.getByText('Khách hàng đã tồn tại', { exact: true })).toBeVisible();
  await screenshot(page, 'customer-duplicate');
  await page.getByRole('button', { name: 'Mở hồ sơ cũ', exact: true }).click();
  await expect(page.locator('main').getByRole('heading', { level: 1 })).toContainText(customer.name);
  expect(new URL(page.url()).searchParams.get('id')).toBe(customer.id);
  const contract = await createContract(page, customer, 'Thiếu tệp', { upload: false });
  await page.getByRole('button', { name: 'Gửi duyệt', exact: true }).click();
  await expect(page.getByRole('dialog').getByRole('button', { name: 'Xác nhận gửi duyệt', exact: true })).toBeDisabled();
  await expect(page.getByText('Hồ sơ thiếu thông tin bắt buộc (PB-03)', { exact: true })).toBeVisible();
  const forcedSubmit = await request.post(`/api/v1/contracts/${contract.id}/submit`, { headers: headers(), data: {} });
  expect(forcedSubmit.status()).toBe(400);
  expect((await getJson(request, `/api/v1/contracts/${contract.id}`)).status).toBe('Draft');
  expect((await getJson(request, '/api/v1/approvals/pending', users.legal)).some(item => item.documentId === contract.id)).toBe(false);
  await screenshot(page, 'submit-missing-attachment');
  evidence.scenarios.push({ outcome: 'SubmissionBlocked', customer, contractId: contract.id, contractCode: contract.code, contractStatus: 'Draft' });
});

test('PB-02: suspended customers cannot be selected or used for a new Contract', async ({ page, request }) => {
  const customer = await createCustomer(page, 'Tạm ngưng');
  // Only this test's synthetic Customer is changed, in the explicitly selected E2E database.
  expect(customer.id).toMatch(/^[0-9a-f-]{36}$/);
  queryDatabase(`UPDATE customers SET status = 'Suspended' WHERE id = '${customer.id}'`);
  const activeResponse = page.waitForResponse(response => response.url().includes('/api/v1/customers?status=Active'));
  await page.goto('/hop-dong/tao-moi');
  const active = await (await activeResponse).json();
  expect(active.some(item => item.id === customer.id)).toBe(false);
  await page.getByText('Chọn khách hàng', { exact: true }).click();
  await page.getByPlaceholder('Tìm theo tên, mã khách hàng hoặc mã số thuế').fill(customer.taxCode);
  await expect(page.getByText('Không có khách hàng phù hợp.', { exact: true })).toBeVisible();
  await screenshot(page, 'suspended-customer-excluded');
  const response = await request.post('/api/v1/contracts', {
    headers: { ...headers(), 'Idempotency-Key': crypto.randomUUID() },
    multipart: {
      name: 'Không tạo cho khách hàng Tạm ngưng', customerId: customer.id,
      startDate: '2026-12-01', endDate: '2027-11-30', value: '1000000', currency: 'VND',
      paymentTerms: 'Thanh toán chuyển khoản.', serviceTerms: 'Giao nhận vận tải.',
    },
  });
  expect(response.status()).toBe(400);
  evidence.scenarios.push({ outcome: 'SuspendedCustomerBlocked', customerId: customer.id, customerCode: customer.code });
});
