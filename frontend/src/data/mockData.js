export const MOCK_CUSTOMERS = [
  {
    id: 'KH-2026-0148',
    taxCode: '0314582796',
    name: 'Công ty TNHH Logistics Hải An',
    address: '25 Nguyễn Thị Minh Khai, Phường Sài Gòn, TP. Hồ Chí Minh',
    representative: 'Trần Minh Hải',
    position: 'Giám đốc',
    contactPerson: 'Nguyễn Thị Lan',
    phone: '0903 456 789',
    email: 'lan.nguyen@haianlogistics.vn',
    status: 'active',
    statusText: 'Đang hoạt động',
    createdDate: '27/10/2026 · 09:30',
    creator: 'Nguyễn Minh Anh',
    department: 'Kinh doanh'
  },
  {
    id: 'KH-2026-0102',
    taxCode: '0201985432',
    name: 'Công ty CP Xuất nhập khẩu Đông Phương',
    address: '104 Lê Duẩn, Phường Bến Nghé, Quận 1, TP. Hồ Chí Minh',
    representative: 'Lê Hoàng Nam',
    position: 'Tổng Giám đốc',
    contactPerson: 'Phạm Thu Trang',
    phone: '0912 345 678',
    email: 'trang.pham@dongphuongexp.com',
    status: 'active',
    statusText: 'Đang hoạt động',
    createdDate: '15/09/2026 · 14:20',
    creator: 'Nguyễn Minh Anh',
    department: 'Kinh doanh'
  },
  {
    id: 'KH-2026-0126',
    taxCode: '0312876540',
    name: 'Công ty TNHH Thương mại Biển Việt',
    address: '48 Tôn Đức Thắng, Phường Bến Nghé, Quận 1, TP. Hồ Chí Minh',
    representative: 'Vũ Quốc Bảo',
    position: 'Giám đốc Điều hành',
    contactPerson: 'Đặng Mai Phương',
    phone: '0988 765 432',
    email: 'phuong.dang@bienviet.vn',
    status: 'active',
    statusText: 'Đang hoạt động',
    createdDate: '02/10/2026 · 10:15',
    creator: 'Nguyễn Minh Anh',
    department: 'Kinh doanh'
  }
];

export const MOCK_CONTRACT = {
  id: 'HD-2026-0086',
  name: 'Vận chuyển container nội địa',
  customer: MOCK_CUSTOMERS[0],
  startDate: '01/11/2026',
  endDate: '31/10/2027',
  value: '2.400.000.000',
  currency: 'VND',
  currencyText: 'VND — Việt Nam Đồng',
  paymentTerms: 'Thanh toán bằng chuyển khoản trong vòng 30 ngày kể từ ngày nhận đủ hóa đơn và biên bản đối soát được xác nhận.',
  serviceTerms: 'Vận chuyển container đường biển tuyến Hải Phòng – Cát Lái. Lịch tàu, sản lượng và đơn giá theo phụ lục được hai bên thống nhất.',
  status: 'draft',
  statusText: 'Nháp',
  createdDate: '27/10/2026 · 09:30',
  creator: 'Nguyễn Minh Anh',
  department: 'Kinh doanh',
  attachments: [
    { name: 'Ban_thao_hop_dong_HD-2026-0086.pdf', size: '2.4 MB', uploadDate: '27/10/2026 09:32' },
    { name: 'Giay_phep_DKKD_HaiAn_Logistics.pdf', size: '1.1 MB', uploadDate: '27/10/2026 09:33' }
  ]
};

export const MOCK_APPROVAL_WORKFLOW_STEPS = [
  { step: 1, roleName: 'Nhân viên Pháp chế', department: 'Pháp chế', description: 'Kiểm tra tính pháp lý và điều khoản hợp đồng' },
  { step: 2, roleName: 'Giám đốc', department: 'Ban Giám đốc', description: 'Xem xét và phê duyệt ban hành hợp đồng' }
];

export const MOCK_APPROVAL_INBOX = [
  {
    id: 'HD-2026-0086',
    contractName: 'Vận chuyển container nội địa',
    customer: MOCK_CUSTOMERS[0],
    value: '2.400.000.000 VND',
    creator: 'Nguyễn Minh Anh',
    department: 'Kinh doanh',
    submittedAt: '28/10/2026 · 14:15',
    currentStep: 1,
    currentStepName: 'Bước 1: Pháp chế kiểm tra',
    assignedRole: 'NV_PHAP_CHE',
    assignedRoleName: 'Nhân viên Pháp chế',
    status: 'pending_legal',
    statusBadge: { text: 'Chờ Pháp chế', type: 'warning' },
    history: [
      { step: 0, action: 'Gửi duyệt', actor: 'Nguyễn Minh Anh', role: 'Nhân viên Kinh doanh', time: '28/10/2026 · 14:15', note: 'Kính trình Pháp chế kiểm tra và chuyển Ban Giám đốc phê duyệt.' }
    ]
  },
  {
    id: 'HD-2026-0079',
    contractName: 'Bốc xếp cảng biển Tân Thuận 2026-2027',
    customer: MOCK_CUSTOMERS[1],
    value: '4.850.000.000 VND',
    creator: 'Trần Văn Bình',
    department: 'Kinh doanh',
    submittedAt: '27/10/2026 · 10:30',
    currentStep: 2,
    currentStepName: 'Bước 2: Ban Giám đốc phê duyệt',
    assignedRole: 'GIAM_DOC',
    assignedRoleName: 'Giám đốc',
    status: 'pending_director',
    statusBadge: { text: 'Chờ Giám đốc duyệt', type: 'warning' },
    history: [
      { step: 0, action: 'Gửi duyệt', actor: 'Trần Văn Bình', role: 'Nhân viên Kinh doanh', time: '27/10/2026 · 10:30', note: 'Trình hồ sơ hợp đồng bốc xếp cảng.' },
      { step: 1, action: 'Đồng ý', actor: 'Phạm Quốc Minh', role: 'Nhân viên Pháp chế', time: '27/10/2026 · 16:45', note: 'Đã kiểm tra điều khoản pháp lý và bảo lãnh, đủ điều kiện trình Ban Giám đốc.' }
    ]
  },
  {
    id: 'HD-2026-0062',
    contractName: 'Dịch vụ gom hàng LCL Cát Lái – Hải Phòng',
    customer: MOCK_CUSTOMERS[2],
    value: '1.200.000.000 VND',
    creator: 'Nguyễn Minh Anh',
    department: 'Kinh doanh',
    submittedAt: '25/10/2026 · 08:30',
    currentStep: 2,
    currentStepName: 'Hoàn tất phê duyệt',
    assignedRole: 'GIAM_DOC',
    assignedRoleName: 'Giám đốc',
    status: 'approved',
    statusBadge: { text: 'Đã duyệt', type: 'success' },
    history: [
      { step: 0, action: 'Gửi duyệt', actor: 'Nguyễn Minh Anh', role: 'Nhân viên Kinh doanh', time: '25/10/2026 · 08:30', note: 'Trình duyệt hợp đồng gom hàng LCL.' },
      { step: 1, action: 'Đồng ý', actor: 'Võ Thị Trang', role: 'Nhân viên Pháp chế', time: '25/10/2026 · 11:20', note: 'Điều khoản đạt tiêu chuẩn.' },
      { step: 2, action: 'Phê duyệt', actor: 'Hoàng Đức Hùng', role: 'Giám đốc', time: '25/10/2026 · 15:00', note: 'Đồng ý ban hành hợp đồng dịch vụ.' }
    ]
  },
  {
    id: 'HD-2026-0055',
    contractName: 'Dịch vụ lưu kho bãi ICD Phước Long',
    customer: MOCK_CUSTOMERS[0],
    value: '950.000.000 VND',
    creator: 'Trần Văn Bình',
    department: 'Kinh doanh',
    submittedAt: '22/10/2026 · 16:00',
    currentStep: 1,
    currentStepName: 'Yêu cầu sửa đổi',
    assignedRole: 'NV_KINH_DOANH',
    assignedRoleName: 'Nhân viên Kinh doanh',
    status: 'revision_requested',
    statusBadge: { text: 'Yêu cầu sửa', type: 'error' },
    history: [
      { step: 0, action: 'Gửi duyệt', actor: 'Trần Văn Bình', role: 'Nhân viên Kinh doanh', time: '22/10/2026 · 16:00', note: 'Trình duyệt hợp đồng kho bãi.' },
      { step: 1, action: 'Yêu cầu sửa', actor: 'Phạm Quốc Minh', role: 'Nhân viên Pháp chế', time: '23/10/2026 · 09:15', note: 'Thiếu điều khoản phạt chậm thanh toán và chưa có phụ lục bảo hiểm hàng hóa lưu kho. Đề nghị bổ sung trước khi trình lại.' }
    ]
  }
];
