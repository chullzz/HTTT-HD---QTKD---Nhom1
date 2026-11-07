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
