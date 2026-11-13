import { useState, useEffect } from 'react';
import { MOCK_CUSTOMERS } from '../data/mockData.js';
import { getDevUserId, setDevUserId } from './api.js';

const APPROVAL_STORAGE_KEY = 'qtkd.approvalInbox.v2';
const EVENT_NAME = 'qtkd-approval-store-updated';

// Hàm định dạng thời gian dùng chung (Standards #4)
export function formatTimestamp(d = new Date()) {
  const pad = (n) => n.toString().padStart(2, '0');
  return `${pad(d.getDate())}/${pad(d.getMonth() + 1)}/${d.getFullYear()} · ${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

// Kiểm tra thông tin bắt buộc của bản nháp hợp đồng, dùng chung cho form, popup và store (PB-03, Standards #3 review lượt 3)
export function validateContractDraft(contract) {
  const errors = {};
  if (!contract) {
    return { isValid: false, errors: { form: 'Dữ liệu hợp đồng không hợp lệ.' }, message: 'Dữ liệu hợp đồng không hợp lệ.' };
  }
  if (!contract.name?.trim()) {
    errors.name = 'Tên hợp đồng là bắt buộc, không được để trống.';
  }
  if (!contract.customer?.name || !contract.customer?.id) {
    errors.customer = 'Khách hàng là bắt buộc.';
  } else if (contract.customer.status === 'Suspended') {
    errors.customer = 'Khách hàng đang tạm ngưng, không thể gửi duyệt.';
  }
  const numericValue = Number(String(contract.value ?? '').replace(/[^\d.-]/g, ''));
  if (!contract.value?.toString().trim() || !Number.isFinite(numericValue) || numericValue <= 0) {
    errors.value = 'Giá trị hợp đồng phải lớn hơn 0.';
  }
  const start = contract.startDate ? new Date(contract.startDate) : null;
  const end = contract.endDate ? new Date(contract.endDate) : null;
  if (!contract.startDate?.trim() || !contract.endDate?.trim() || Number.isNaN(start?.getTime()) || Number.isNaN(end?.getTime())) {
    errors.dates = 'Thời hạn hiệu lực hợp đồng (ngày bắt đầu và kết thúc) là bắt buộc.';
  } else if (start > end) {
    errors.dates = 'Ngày bắt đầu phải trước hoặc trùng ngày kết thúc.';
  }
  if (!contract.paymentTerms?.trim()) {
    errors.paymentTerms = 'Điều khoản thanh toán là bắt buộc, không được để trống.';
  }
  if (!contract.serviceTerms?.trim()) {
    errors.serviceTerms = 'Điều khoản dịch vụ là bắt buộc, không được để trống.';
  }
  if (!contract.attachments?.length) {
    errors.files = 'Hợp đồng phải có ít nhất một tệp đính kèm để gửi duyệt.';
  }

  const invalidFields = Object.keys(errors);
  return {
    isValid: invalidFields.length === 0,
    errors,
    message: invalidFields.length > 0 ? errors[invalidFields[0]] : ''
  };
}

// Sinh mã hợp đồng mới không trùng bất kỳ hồ sơ nào đã có trong kho phê duyệt (Spec #2 review lượt 3)
export function generateContractId(existingDossiers = getStoredDossiers()) {
  const used = new Set((existingDossiers || []).map((item) => item.id));
  let maxSequence = 0;
  used.forEach((id) => {
    const match = /^HD-\d{4}-(\d+)$/.exec(id || '');
    if (match) {
      maxSequence = Math.max(maxSequence, Number(match[1]));
    }
  });

  let nextSequence = maxSequence + 1;
  let candidate = `HD-2026-${String(nextSequence).padStart(4, '0')}`;
  while (used.has(candidate)) {
    nextSequence += 1;
    candidate = `HD-2026-${String(nextSequence).padStart(4, '0')}`;
  }
  return candidate;
}

// Danh sách người dùng chuẩn hệ thống theo IdentitySeed.cs
export const MOCK_USERS = [
  {
    id: '9a7e3c51-2d4b-4f6a-8c1e-000000000001',
    fullName: 'Nguyễn Minh Anh',
    email: 'minhanh@abc.local',
    departmentName: 'Kinh doanh',
    roleCode: 'NV_KINH_DOANH',
    roleName: 'Nhân viên Kinh doanh'
  },
  {
    id: '9a7e3c51-2d4b-4f6a-8c1e-000000000002',
    fullName: 'Trần Văn Bình',
    email: 'vanbinh@abc.local',
    departmentName: 'Kinh doanh',
    roleCode: 'NV_KINH_DOANH',
    roleName: 'Nhân viên Kinh doanh'
  },
  {
    id: '9a7e3c51-2d4b-4f6a-8c1e-000000000003',
    fullName: 'Lê Thu Hà',
    email: 'thuha@abc.local',
    departmentName: 'Kinh doanh',
    roleCode: 'TP_KINH_DOANH',
    roleName: 'Trưởng phòng Kinh doanh'
  },
  {
    id: '9a7e3c51-2d4b-4f6a-8c1e-000000000004',
    fullName: 'Phạm Quốc Minh',
    email: 'quocminh@abc.local',
    departmentName: 'Pháp chế',
    roleCode: 'NV_PHAP_CHE',
    roleName: 'Nhân viên Pháp chế'
  },
  {
    id: '9a7e3c51-2d4b-4f6a-8c1e-000000000005',
    fullName: 'Võ Thị Trang',
    email: 'thitrang@abc.local',
    departmentName: 'Pháp chế',
    roleCode: 'NV_PHAP_CHE',
    roleName: 'Nhân viên Pháp chế'
  },
  {
    id: '9a7e3c51-2d4b-4f6a-8c1e-000000000006',
    fullName: 'Hoàng Đức Hùng',
    email: 'duchung@abc.local',
    departmentName: 'Ban Giám đốc',
    roleCode: 'GIAM_DOC',
    roleName: 'Giám đốc'
  },
  {
    id: '9a7e3c51-2d4b-4f6a-8c1e-000000000007',
    fullName: 'Đỗ Hải Nam',
    email: 'hainam@abc.local',
    departmentName: 'Quản trị hệ thống',
    roleCode: 'QUAN_TRI',
    roleName: 'Quản trị hệ thống'
  }
];

export function getCurrentUser() {
  // Đăng nhập giả chỉ tồn tại ở môi trường dev (hiến chương & docs/deferred.md).
  // Ngoài dev chưa có đăng nhập thật (PB-07) nên không cấp danh tính giả.
  if (!import.meta.env.DEV) return null;
  const currentId = getDevUserId();
  const found = MOCK_USERS.find(u => u.id === currentId);
  return found || MOCK_USERS[3]; // Mặc định là Phạm Quốc Minh (Pháp chế)
}

export function switchCurrentUser(userId) {
  if (!import.meta.env.DEV) return;
  setDevUserId(userId);
  window.dispatchEvent(new CustomEvent('dev-user-changed', { detail: userId }));
}

// Lộ trình duyệt 2 bước của Sprint 1 và Người duyệt hợp lệ của từng bước (ADR 0006)
export const APPROVAL_STEPS = [
  { step: 1, roleCode: 'NV_PHAP_CHE', stepName: 'Bước 1: Pháp chế kiểm tra' },
  { step: 2, roleCode: 'GIAM_DOC', stepName: 'Bước 2: Ban Giám đốc phê duyệt' }
];

// Danh sách Người duyệt của một bước: đúng vai trò của bước và trừ người đã Gửi duyệt (ADR 0006)
export function getStepApprovers(step, submitter = getCurrentUser()) {
  const stepConfig = APPROVAL_STEPS.find((item) => item.step === step);
  if (!stepConfig || !submitter) return [];
  return MOCK_USERS.filter(
    (user) => user.roleCode === stepConfig.roleCode && user.id !== submitter.id
  );
}

// Các bước sẽ không còn Người duyệt hợp lệ nếu người dùng hiện tại đứng ra Gửi duyệt (ADR 0006)
export function getStepsWithoutApprover(submitter = getCurrentUser()) {
  return APPROVAL_STEPS.filter((step) => getStepApprovers(step.step, submitter).length === 0);
}

// Người đã Gửi duyệt không thuộc danh sách Người duyệt của Lượt duyệt (ADR 0006)
export function isDossierSubmitter(item, user) {
  if (!item || !user) return false;
  return item.creatorId === user.id || item.creator === user.fullName;
}

// Hàm xác định hồ sơ có thuộc phạm vi thẩm quyền của người dùng hay không (PB-04, FR-004, Standards #3 & Spec #3)
export function isItemInUserScope(item, currentUser) {
  if (!item || !currentUser) return false;
  const role = currentUser.roleCode;
  const isSubmitter = isDossierSubmitter(item, currentUser);

  if (role === 'NV_PHAP_CHE') {
    // Pháp chế: Chỉ thấy hồ sơ đang chờ Pháp chế kiểm tra (Bước 1), trừ hồ sơ chính mình gửi (ADR 0006)
    return item.status === 'pending_legal' && !isSubmitter;
  }
  if (role === 'GIAM_DOC') {
    // Giám đốc: Chỉ thấy hồ sơ đang chờ Giám đốc duyệt (Bước 2), trừ hồ sơ chính mình gửi (ADR 0006)
    return item.status === 'pending_director' && !isSubmitter;
  }
  if (role === 'NV_KINH_DOANH' || role === 'TP_KINH_DOANH') {
    // Kinh doanh: CHỈ THẤY HỒ SƠ DO CHÍNH MÌNH TẠO (Minh Anh không thấy của Văn Bình và ngược lại)
    const isMyContract = item.creatorId === currentUser.id || item.creator === currentUser.fullName;
    return isMyContract;
  }
  if (role === 'QUAN_TRI') {
    // Quản trị hệ thống: Được xem toàn bộ hồ sơ với vai trò giám sát
    return true;
  }
  return false;
}

// Quyền xử lý bước duyệt hiện tại: đúng vai trò của bước và không phải người đã Gửi duyệt (PB-05, PB-06, ADR 0006)
export function canUserApproveStep(dossier, user) {
  if (!dossier || !user) return false;
  if (isDossierSubmitter(dossier, user)) return false;
  if (dossier.status === 'pending_legal') return user.roleCode === 'NV_PHAP_CHE';
  if (dossier.status === 'pending_director') return user.roleCode === 'GIAM_DOC';
  return false;
}

// Dữ liệu mẫu khởi tạo chi tiết cho từng hồ sơ
export const INITIAL_APPROVAL_DOSSIERS = [
  {
    id: 'HD-2026-0086',
    contractName: 'Vận chuyển container nội địa tuyến Bắc Nam',
    customer: MOCK_CUSTOMERS[0],
    value: '2.400.000.000 VND',
    currency: 'VND',
    startDate: '01/11/2026',
    endDate: '31/10/2027',
    creator: 'Nguyễn Minh Anh',
    creatorId: '9a7e3c51-2d4b-4f6a-8c1e-000000000001',
    department: 'Kinh doanh',
    submittedAt: '28/10/2026 · 14:15',
    currentStep: 1,
    currentStepName: 'Bước 1: Pháp chế kiểm tra',
    assignedRole: 'NV_PHAP_CHE',
    assignedRoleName: 'Nhân viên Pháp chế',
    status: 'pending_legal',
    statusBadge: { text: 'Chờ Pháp chế', type: 'warning' },
    serviceTerms: 'Vận chuyển container đường biển tuyến Hải Phòng – Cát Lái. Lịch tàu tối thiểu 02 chuyến/tuần, cam kết giải phóng hàng trong vòng 48h kể từ khi cập cảng. Sản lượng tối thiểu 150 TEU/tháng.',
    paymentTerms: 'Thanh toán bằng chuyển khoản trong vòng 30 ngày kể từ ngày nhận đủ hóa đơn GTGT hợp lệ và biên bản đối soát cước vận chuyển có xác nhận của hai bên.',
    attachments: [
      { name: 'Ban_thao_hop_dong_HD-2026-0086.pdf', size: '2.4 MB', uploadDate: '28/10/2026 14:00' },
      { name: 'Giay_phep_DKKD_HaiAn_Logistics.pdf', size: '1.1 MB', uploadDate: '28/10/2026 14:05' },
      { name: 'Phu_luc_don_gia_cuoc_tuyen_BacNam.pdf', size: '850 KB', uploadDate: '28/10/2026 14:10' }
    ],
    history: [
      {
        step: 0,
        action: 'Gửi duyệt',
        actor: 'Nguyễn Minh Anh',
        role: 'Nhân viên Kinh doanh',
        time: '28/10/2026 · 14:15',
        note: 'Kính trình bộ phận Pháp chế kiểm tra và chuyển Ban Giám đốc phê duyệt ban hành.'
      }
    ]
  },
  {
    id: 'HD-2026-0079',
    contractName: 'Bốc xếp cảng biển Tân Thuận 2026-2027',
    customer: MOCK_CUSTOMERS[1],
    value: '4.850.000.000 VND',
    currency: 'VND',
    startDate: '15/11/2026',
    endDate: '14/11/2027',
    creator: 'Trần Văn Bình',
    creatorId: '9a7e3c51-2d4b-4f6a-8c1e-000000000002',
    department: 'Kinh doanh',
    submittedAt: '27/10/2026 · 10:30',
    currentStep: 2,
    currentStepName: 'Bước 2: Ban Giám đốc phê duyệt',
    assignedRole: 'GIAM_DOC',
    assignedRoleName: 'Giám đốc',
    status: 'pending_director',
    statusBadge: { text: 'Chờ Giám đốc duyệt', type: 'warning' },
    serviceTerms: 'Cung cấp dịch vụ xếp dỡ hàng bách hóa, hàng siêu trường siêu trọng tại cầu cảng Tân Thuận. Năng suất bốc dỡ cam kết 2.500 tấn/ngày. Bố trí đầy đủ xe cẩu và công nhân có chứng chỉ an toàn hàng hải.',
    paymentTerms: 'Tạm ứng 20% khi ký hợp đồng. Quyết toán từng đợt theo khối lượng nghiệm thu thực tế, thanh toán chuyển khoản trong hạn 15 ngày làm việc.',
    attachments: [
      { name: 'Ban_thao_hop_dong_HD-2026-0079.pdf', size: '3.1 MB', uploadDate: '27/10/2026 10:15' },
      { name: 'Phu_luc_don_gia_boc_xep_TanThuan.pdf', size: '1.4 MB', uploadDate: '27/10/2026 10:20' },
      { name: 'Bien_ban_khao_sat_cau_cang.pdf', size: '920 KB', uploadDate: '27/10/2026 10:25' }
    ],
    history: [
      {
        step: 0,
        action: 'Gửi duyệt',
        actor: 'Trần Văn Bình',
        role: 'Nhân viên Kinh doanh',
        time: '27/10/2026 · 10:30',
        note: 'Trình hồ sơ hợp đồng bốc xếp cảng Tân Thuận cho khách hàng Đông Phương.'
      },
      {
        step: 1,
        action: 'Đồng ý',
        actor: 'Phạm Quốc Minh',
        role: 'Nhân viên Pháp chế',
        time: '27/10/2026 · 16:45',
        note: 'Đã kiểm tra kỹ các điều khoản bồi thường rủi ro va chạm cầu cảng và giới hạn trách nhiệm. Kính trình Giám đốc phê duyệt.'
      }
    ]
  },
  {
    id: 'HD-2026-0062',
    contractName: 'Dịch vụ gom hàng LCL Cát Lái – Hải Phòng',
    customer: MOCK_CUSTOMERS[2],
    value: '1.200.000.000 VND',
    currency: 'VND',
    startDate: '01/10/2026',
    endDate: '30/09/2027',
    creator: 'Nguyễn Minh Anh',
    creatorId: '9a7e3c51-2d4b-4f6a-8c1e-000000000001',
    department: 'Kinh doanh',
    submittedAt: '25/10/2026 · 08:30',
    currentStep: 2,
    currentStepName: 'Hoàn tất phê duyệt',
    assignedRole: 'GIAM_DOC',
    assignedRoleName: 'Giám đốc',
    status: 'approved',
    statusBadge: { text: 'Đã duyệt', type: 'active' },
    serviceTerms: 'Tiếp nhận, phân loại, đóng ghép và vận chuyển hàng lẻ (LCL) qua kho CFS Cát Lái đến cảng Hải Phòng. Thời gian vận chuyển toàn trình tối đa 4 ngày.',
    paymentTerms: 'Thanh toán cước theo từng lô hàng, hoàn tất chuyển khoản trước khi bàn giao lệnh giao hàng (D/O).',
    attachments: [
      { name: 'Ban_thao_HD-2026-0062_LCL.pdf', size: '1.8 MB', uploadDate: '25/10/2026 08:15' },
      { name: 'Quy_trinh_dong_rut_hang_kho_CFS.pdf', size: '750 KB', uploadDate: '25/10/2026 08:20' }
    ],
    history: [
      {
        step: 0,
        action: 'Gửi duyệt',
        actor: 'Nguyễn Minh Anh',
        role: 'Nhân viên Kinh doanh',
        time: '25/10/2026 · 08:30',
        note: 'Trình duyệt hợp đồng gom hàng CFS Cát Lái.'
      },
      {
        step: 1,
        action: 'Đồng ý',
        actor: 'Võ Thị Trang',
        role: 'Nhân viên Pháp chế',
        time: '25/10/2026 · 11:20',
        note: 'Các điều khoản lưu kho CFS và trách nhiệm thất thoát hàng đạt chuẩn.'
      },
      {
        step: 2,
        action: 'Phê duyệt',
        actor: 'Hoàng Đức Hùng',
        role: 'Giám đốc',
        time: '25/10/2026 · 15:00',
        note: 'Đồng ý ban hành hợp đồng dịch vụ vận tải hàng lẻ.'
      }
    ]
  },
  {
    id: 'HD-2026-0055',
    contractName: 'Dịch vụ lưu kho bãi ICD Phước Long',
    customer: MOCK_CUSTOMERS[0],
    value: '950.000.000 VND',
    currency: 'VND',
    startDate: '20/10/2026',
    endDate: '19/10/2027',
    creator: 'Trần Văn Bình',
    creatorId: '9a7e3c51-2d4b-4f6a-8c1e-000000000002',
    department: 'Kinh doanh',
    submittedAt: '22/10/2026 · 16:00',
    currentStep: 1,
    currentStepName: 'Yêu cầu sửa đổi',
    assignedRole: 'NV_KINH_DOANH',
    assignedRoleName: 'Nhân viên Kinh doanh',
    status: 'revision_requested',
    statusBadge: { text: 'Yêu cầu sửa', type: 'error' },
    serviceTerms: 'Lưu kho tiêu chuẩn và bãi chứa container rỗng tại ICD Phước Long. Cung cấp dịch vụ bốc xếp nội bãi và bảo vệ 24/7.',
    paymentTerms: 'Thanh toán phí lưu kho định kỳ vào ngày 05 hàng tháng bằng hình thức ủy nhiệm chi ngân hàng.',
    attachments: [
      { name: 'Ban_thao_HD-2026-0055_KhoBai.pdf', size: '2.0 MB', uploadDate: '22/10/2026 15:45' },
      { name: 'Phu_luc_vi_tri_luu_kho_ICD.pdf', size: '1.2 MB', uploadDate: '22/10/2026 15:50' }
    ],
    history: [
      {
        step: 0,
        action: 'Gửi duyệt',
        actor: 'Trần Văn Bình',
        role: 'Nhân viên Kinh doanh',
        time: '22/10/2026 · 16:00',
        note: 'Kính trình bộ phận Pháp chế kiểm tra hồ sơ thuê kho bãi ICD.'
      },
      {
        step: 1,
        action: 'Yêu cầu sửa',
        actor: 'Phạm Quốc Minh',
        role: 'Nhân viên Pháp chế',
        time: '23/10/2026 · 09:15',
        note: 'Thiếu điều khoản phạt chậm thanh toán và chưa có phụ lục bảo hiểm hàng hóa lưu kho. Đề nghị bổ sung trước khi trình lại.'
      }
    ]
  }
];

// Lấy danh sách hồ sơ từ localStorage hoặc khởi tạo
export function getStoredDossiers() {
  try {
    const raw = localStorage.getItem(APPROVAL_STORAGE_KEY);
    if (raw) {
      const parsed = JSON.parse(raw);
      if (Array.isArray(parsed) && parsed.length > 0) {
        return parsed;
      }
    }
  } catch (e) {
    console.error('Failed to parse approval dossiers from storage', e);
  }
  // Khởi tạo mặc định
  saveStoredDossiers(INITIAL_APPROVAL_DOSSIERS);
  return INITIAL_APPROVAL_DOSSIERS;
}

export function saveStoredDossiers(dossiers) {
  try {
    localStorage.setItem(APPROVAL_STORAGE_KEY, JSON.stringify(dossiers));
    window.dispatchEvent(new CustomEvent(EVENT_NAME, { detail: dossiers }));
  } catch (e) {
    console.error('Failed to save approval dossiers to storage', e);
  }
}

export function getDossierById(id) {
  const list = getStoredDossiers();
  return list.find(item => item.id === id) || null;
}

// 1. Thao tác: Gửi duyệt hợp đồng (từ ContractPage PB-03)
export function submitContractToApprovalInbox(contractData) {
  // Kiểm tra tính đầy đủ bắt buộc của dữ liệu hồ sơ bằng validator dùng chung (PB-03, Spec #4)
  const validation = validateContractDraft(contractData);
  if (!validation.isValid) {
    throw new Error(validation.message);
  }

  const name = contractData.name.trim();
  const value = contractData.value.toString().trim();
  const customer = contractData.customer;
  const startDate = contractData.startDate.trim();
  const endDate = contractData.endDate.trim();
  const paymentTerms = contractData.paymentTerms.trim();
  const serviceTerms = contractData.serviceTerms.trim();

  const list = getStoredDossiers();
  const currentUser = getCurrentUser();

  // Ngoài dev không có danh tính giả: không cho Gửi duyệt (PB-07 sẽ thay bằng đăng nhập thật)
  if (!currentUser) {
    throw new Error('Chưa có người dùng đăng nhập. Đăng nhập giả chỉ bật ở môi trường dev; đăng nhập thật sẽ có ở PB-07.');
  }

  // Danh sách Người duyệt rỗng thì không cho Gửi duyệt (ADR 0006)
  const stepsWithoutApprover = getStepsWithoutApprover(currentUser);
  if (stepsWithoutApprover.length > 0) {
    const stepNames = stepsWithoutApprover.map((step) => step.stepName).join(', ');
    throw new Error(
      `Không thể gửi duyệt: ${stepNames} không còn Người duyệt hợp lệ vì bạn là người Gửi duyệt (ADR 0006). Cần phân công người duyệt khác trước khi trình hồ sơ.`
    );
  }

  const timeStr = formatTimestamp();
  const contractId = contractData.id || `HD-2026-${Math.floor(1000 + Math.random() * 9000)}`;

  const existingIndex = list.findIndex(i => i.id === contractId);

  // Kiểm tra trạng thái hiện có của hồ sơ (Spec #1, ADR 0004 & PB-06)
  if (existingIndex >= 0) {
    const existing = list[existingIndex];
    // Duy nhất Người phụ trách được sửa và Gửi duyệt lại hồ sơ (CONTEXT.md)
    if (existing.creatorId !== currentUser.id && existing.creator !== currentUser.fullName) {
      throw new Error(
        `Chỉ Người phụ trách ${existing.creator} được sửa và Gửi duyệt lại hồ sơ ${existing.id} (CONTEXT.md).`
      );
    }
    if (existing.status === 'rejected') {
      throw new Error('Hồ sơ hợp đồng đã bị Từ chối vĩnh viễn (ADR 0004), không thể gửi duyệt lại.');
    }
    if (existing.status === 'pending_legal' || existing.status === 'pending_director') {
      throw new Error('Hồ sơ hợp đồng đang trong quá trình phê duyệt, không thể gửi lại.');
    }
    if (existing.status === 'approved') {
      throw new Error('Hồ sơ hợp đồng đã được phê duyệt hoàn tất, không thể gửi lại.');
    }

    // Trường hợp gửi lại hồ sơ đang ở trạng thái Yêu cầu sửa đổi (revision_requested)
    // BẮT BUỘC GIỮ LẠI TOÀN BỘ LỊCH SỬ CŨ, append thêm log "Gửi duyệt lại"
    const updatedDossier = {
      ...existing,
      contractName: name,
      customer: customer,
      value: `${value} ${contractData.currency || 'VND'}`,
      currency: contractData.currency || 'VND',
      startDate: startDate,
      endDate: endDate,
      serviceTerms: serviceTerms,
      paymentTerms: paymentTerms,
      attachments: contractData.attachments && contractData.attachments.length > 0 
        ? contractData.attachments 
        : (existing.attachments || []),
      currentStep: 1,
      currentStepName: 'Bước 1: Pháp chế kiểm tra',
      assignedRole: 'NV_PHAP_CHE',
      assignedRoleName: 'Nhân viên Pháp chế',
      status: 'pending_legal',
      statusBadge: { text: 'Chờ Pháp chế', type: 'warning' },
      history: [
        ...(existing.history || []),
        {
          step: 0,
          action: 'Gửi duyệt lại',
          actor: currentUser.fullName,
          role: currentUser.roleName,
          time: timeStr,
          note: 'Đã hoàn tất chỉnh sửa theo yêu cầu giải trình và trình lại hồ sơ.'
        }
      ]
    };

    const updatedList = [...list];
    updatedList[existingIndex] = updatedDossier;
    saveStoredDossiers(updatedList);
    return updatedDossier;
  }

  // Tạo hồ sơ mới lần đầu
  const newDossier = {
    id: contractId,
    contractName: name,
    customer: customer,
    value: `${value} ${contractData.currency || 'VND'}`,
    currency: contractData.currency || 'VND',
    startDate: startDate,
    endDate: endDate,
    creator: currentUser.fullName,
    creatorId: currentUser.id,
    department: currentUser.departmentName,
    submittedAt: timeStr,
    currentStep: 1,
    currentStepName: 'Bước 1: Pháp chế kiểm tra',
    assignedRole: 'NV_PHAP_CHE',
    assignedRoleName: 'Nhân viên Pháp chế',
    status: 'pending_legal',
    statusBadge: { text: 'Chờ Pháp chế', type: 'warning' },
    serviceTerms: serviceTerms,
    paymentTerms: paymentTerms,
    attachments: contractData.attachments && contractData.attachments.length > 0
      ? contractData.attachments
      : [
          { name: `Ban_thao_${contractId}.pdf`, size: '2.4 MB', uploadDate: timeStr },
          { name: 'Giay_to_phap_ly_doanh_nghiep.pdf', size: '1.2 MB', uploadDate: timeStr }
        ],
    history: [
      {
        step: 0,
        action: 'Gửi duyệt',
        actor: currentUser.fullName,
        role: currentUser.roleName,
        time: timeStr,
        note: 'Kính trình bộ phận Pháp chế kiểm tra hồ sơ hợp đồng.'
      }
    ]
  };

  const updatedList = [newDossier, ...list];
  saveStoredDossiers(updatedList);
  return newDossier;
}

// 2. Thao tác: Duyệt hồ sơ (Bước 1 Đồng ý -> Bước 2, Bước 2 Phê duyệt -> Hoàn tất)
export function approveDossier(id, actorUser, note = '') {
  // Đăng nhập giả chỉ bật ở dev: ngoài dev không cho thao tác phê duyệt mock (PB-07)
  if (!import.meta.env.DEV) return null;
  const list = getStoredDossiers();
  const index = list.findIndex(i => i.id === id);
  if (index === -1) return null;

  const current = list[index];
  const user = actorUser || getCurrentUser();
  // Chỉ đúng người duyệt của bước hiện tại mới được xử lý, trừ người đã Gửi duyệt (ADR 0006)
  if (!canUserApproveStep(current, user)) return null;
  const timeStr = formatTimestamp();

  let updated;
  if (current.currentStep === 1) {
    // Bước 1 Pháp chế đồng ý -> chuyển sang Bước 2 Giám đốc
    updated = {
      ...current,
      currentStep: 2,
      currentStepName: 'Bước 2: Ban Giám đốc phê duyệt',
      assignedRole: 'GIAM_DOC',
      assignedRoleName: 'Giám đốc',
      status: 'pending_director',
      statusBadge: { text: 'Chờ Giám đốc duyệt', type: 'warning' },
      history: [
        ...current.history,
        {
          step: 1,
          action: 'Đồng ý',
          actor: user.fullName,
          role: user.roleName,
          time: timeStr,
          note: note || 'Đã kiểm tra tính pháp lý và điều khoản hợp đồng. Đạt yêu cầu trình Ban Giám đốc.'
        }
      ]
    };
  } else {
    // Bước 2 Giám đốc duyệt -> Hoàn tất
    updated = {
      ...current,
      status: 'approved',
      currentStepName: 'Hoàn tất phê duyệt',
      statusBadge: { text: 'Đã duyệt', type: 'active' },
      history: [
        ...current.history,
        {
          step: 2,
          action: 'Phê duyệt',
          actor: user.fullName,
          role: user.roleName,
          time: timeStr,
          note: note || 'Phê duyệt ban hành hợp đồng kinh doanh.'
        }
      ]
    };
  }

  const updatedList = [...list];
  updatedList[index] = updated;
  saveStoredDossiers(updatedList);
  return updated;
}

// 3. Thao tác: Yêu cầu sửa đổi (trả về Kinh doanh) hoặc Từ chối (kết thúc ở trạng thái Từ chối)
export function reviewRejectOrRevision(id, actionType, reasonText, actorUser) {
  // Đăng nhập giả chỉ bật ở dev: ngoài dev không cho thao tác phê duyệt mock (PB-07)
  if (!import.meta.env.DEV) return null;
  const list = getStoredDossiers();
  const index = list.findIndex(i => i.id === id);
  if (index === -1) return null;

  const current = list[index];
  const user = actorUser || getCurrentUser();
  // Yêu cầu sửa / Từ chối cũng chỉ do đúng người duyệt của bước hiện tại thực hiện, trừ người đã Gửi duyệt (ADR 0006)
  if (!canUserApproveStep(current, user)) return null;
  const timeStr = formatTimestamp();
  const isRevision = actionType === 'revision';
  const actionName = isRevision ? 'Yêu cầu sửa' : 'Từ chối';
  const newStatus = isRevision ? 'revision_requested' : 'rejected';

  const updated = {
    ...current,
    status: newStatus,
    currentStepName: isRevision ? 'Yêu cầu sửa đổi' : 'Hồ sơ bị từ chối',
    assignedRole: isRevision ? 'NV_KINH_DOANH' : current.assignedRole,
    assignedRoleName: isRevision ? 'Nhân viên Kinh doanh' : current.assignedRoleName,
    statusBadge: {
      text: isRevision ? 'Yêu cầu sửa' : 'Từ chối',
      type: 'error'
    },
    history: [
      ...current.history,
      {
        step: current.currentStep,
        action: actionName,
        actor: user.fullName,
        role: user.roleName,
        time: timeStr,
        note: reasonText
      }
    ]
  };

  const updatedList = [...list];
  updatedList[index] = updated;
  saveStoredDossiers(updatedList);
  return updated;
}

// 4. Khôi phục lại dữ liệu mẫu ban đầu
export function resetApprovalStore() {
  saveStoredDossiers(INITIAL_APPROVAL_DOSSIERS);
  return INITIAL_APPROVAL_DOSSIERS;
}

// Custom hook để components tự động cập nhật khi store thay đổi
export function useApprovalStore() {
  const [dossiers, setDossiers] = useState(getStoredDossiers);
  const [currentUser, setCurrentUser] = useState(getCurrentUser);

  useEffect(() => {
    const handleStoreChange = (e) => {
      setDossiers(e.detail || getStoredDossiers());
    };
    const handleUserChange = () => {
      setCurrentUser(getCurrentUser());
    };

    window.addEventListener(EVENT_NAME, handleStoreChange);
    window.addEventListener('dev-user-changed', handleUserChange);

    return () => {
      window.removeEventListener(EVENT_NAME, handleStoreChange);
      window.removeEventListener('dev-user-changed', handleUserChange);
    };
  }, []);

  return {
    dossiers,
    currentUser,
    reload: () => setDossiers(getStoredDossiers())
  };
}
