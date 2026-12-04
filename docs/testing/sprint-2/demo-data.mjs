// Dữ liệu cho buổi demo Sprint 2 (TASK-43). Cách dùng: README.md cùng thư mục.
//   node docs/testing/sprint-2/demo-data.mjs            nạp dữ liệu vào qtkd_test sạch theo README
//   node docs/testing/sprint-2/demo-data.mjs kich-hoat  chuyển Bảng giá đã duyệt và tới ngày sang Đang áp dụng
// Script chỉ gọi API như người dùng thật, nên mọi quy tắc nghiệp vụ và nhật ký đều chạy bình thường.

import { readFileSync } from 'node:fs';

const API = process.env.API_URL ?? 'http://localhost:5080';
const PASSWORD = 'Admin@123';
const PORTAL_PASSWORD = 'Khach@123';

async function call(method, path, { token, json, form } = {}) {
  const headers = { 'Idempotency-Key': crypto.randomUUID() };
  if (token) headers.Authorization = `Bearer ${token}`;
  if (json) headers['Content-Type'] = 'application/json';
  const response = await fetch(API + path, { method, headers, body: json ? JSON.stringify(json) : form });
  const text = await response.text();
  if (!response.ok) throw new Error(`${method} ${path} → ${response.status}: ${text.slice(0, 300)}`);
  return text ? JSON.parse(text) : null;
}

async function login(usernameOrEmail) {
  return (await call('POST', '/api/v1/auth/login', { json: { usernameOrEmail, password: PASSWORD } })).accessToken;
}

function toForm(fields) {
  const form = new FormData();
  for (const [key, value] of Object.entries(fields)) form.append(key, value);
  return form;
}

async function approve(token, documentId) {
  const pending = await call('GET', '/api/v1/approvals/pending', { token });
  const approval = pending.find((item) => item.documentId === documentId);
  if (!approval) throw new Error(`Không tìm thấy hồ sơ chờ duyệt ${documentId}.`);
  const { instanceId } = approval;
  await call('POST', `/api/v1/approvals/${instanceId}/decision`, { token, json: { decision: 'Approve' } });
}

async function prepare() {
  const [admin, sales, legal, director] = await Promise.all(['admin', 'minhanh', 'quocminh', 'duchung'].map(login));

  if ((await call('GET', '/api/v1/services', { token: admin })).length > 0) {
    throw new Error('Database đã có Dịch vụ. Kiểm tra dữ liệu demo đã nạp; muốn nạp từ đầu hãy chuẩn bị lại qtkd_test sạch rồi chạy lại (README, mục Chuẩn bị).');
  }

  const groups = Object.fromEntries((await call('GET', '/api/v1/service-groups', { token: admin })).map((g) => [g.code, g.id]));
  const units = {};
  for (const name of ['Container', 'Tấn', 'Chuyến', 'Ngày']) {
    units[name] = (await call('POST', '/api/v1/units-of-measure', { token: admin, json: { name } })).id;
  }
  const vat = (await call('POST', '/api/v1/tax-rates', { token: admin, json: { name: 'VAT 8%', rate: 0.08 } })).id;
  const services = {};
  for (const [code, name, group, unit] of [
    ['BX-CONT', 'Bốc xếp container', 'HANDLING', 'Container'],
    ['LK-CONT', 'Lưu kho container', 'STORAGE', 'Ngày'],
    ['VC-NOIDIA', 'Vận chuyển nội địa', 'TRANSPORT', 'Chuyến'],
  ]) {
    services[code] = (await call('POST', '/api/v1/services', {
      token: admin,
      json: { code, name, serviceGroupId: groups[group], unitOfMeasureId: units[unit], taxRateId: vat, isMandatoryOnPayment: false },
    })).id;
  }

  // Khách hàng có sẵn: dùng cho màn "phiên bản mới" và làm dữ liệu dự phòng.
  const customer = await call('POST', '/api/v1/customers', {
    token: sales,
    json: {
      name: 'Công ty CP Thủy sản Biển Đông', taxCode: '0312345678', address: '45 Trần Phú, Nha Trang',
      representative: 'Lâm Quốc Bảo', contactPerson: 'Phan Thu Ngân', phone: '0912345678', email: 'ngan@biendong.example',
    },
  });
  const year = new Date().getFullYear();
  const pdf = new File([readFileSync(new URL('../../../tests/e2e/fixtures/contract.pdf', import.meta.url))], 'hop-dong.pdf', { type: 'application/pdf' });
  const contract = await call('POST', '/api/v1/contracts', {
    token: sales,
    form: toForm({
      customerId: customer.id, name: 'Hợp đồng dịch vụ kho bãi Biển Đông', startDate: `${year}-01-01`, endDate: `${year + 1}-12-31`,
      value: '1800000000', currency: 'VND', paymentTerms: 'Thanh toán trong 30 ngày', serviceTerms: 'Lưu kho và bốc xếp', files: pdf,
    }),
  });
  await call('POST', `/api/v1/contracts/${contract.id}/submit`, { token: sales });
  await approve(legal, contract.id);
  await approve(director, contract.id);

  const priceList = await call('POST', '/api/v1/pricelists', {
    token: sales,
    form: toForm({
      customerId: customer.id, contractId: contract.id, startDate: `${year}-01-01`, endDate: `${year + 1}-12-31`,
      'lines[0].serviceId': services['BX-CONT'], 'lines[0].unitPrice': '1500000',
      'lines[1].serviceId': services['LK-CONT'], 'lines[1].unitPrice': '250000',
    }),
  });
  await call('POST', `/api/v1/pricelists/${priceList.id}/submit`, { token: sales });
  await approve(director, priceList.id);
  await call('POST', `/api/v1/pricelists/${priceList.id}/activate`, { token: sales });

  // Tài khoản Cổng khách hàng: kích hoạt sau khi đã có hồ sơ Khách hàng thì mới được liên kết.
  const account = await call('POST', '/api/v1/customer-portal/accounts', {
    json: {
      email: 'ngan@biendong.example', password: PORTAL_PASSWORD, confirmPassword: PORTAL_PASSWORD,
      companyName: customer.name, taxCode: '0312345678', phone: '0912345678', contactName: 'Phan Thu Ngân',
    },
  });
  const activationToken = new URL(account.activationUrl).searchParams.get('token');
  await call('POST', '/api/v1/customer-portal/accounts/activate', { json: { token: activationToken } });

  console.log('Đã nạp dữ liệu demo:');
  console.log(`  Dịch vụ: ${Object.keys(services).join(', ')}`);
  console.log(`  Khách hàng có sẵn: ${customer.code} ${customer.name}, Hợp đồng ${contract.code}, Bảng giá ${priceList.code} đang áp dụng`);
  console.log(`  Cổng khách hàng: ngan@biendong.example / ${PORTAL_PASSWORD}`);
}

async function activate() {
  const { activatedCount } = await call('POST', '/api/v1/pricelists/activate-due', { token: await login('minhanh') });
  console.log(`Đã chuyển ${activatedCount} Bảng giá sang Đang áp dụng.`);
}

try {
  await (process.argv[2] === 'kich-hoat' ? activate() : prepare());
} catch (error) {
  console.error(error.cause?.code === 'ECONNREFUSED' ? `Không kết nối được ${API}. Hãy chạy backend trước.` : error.message);
  process.exitCode = 1;
}
