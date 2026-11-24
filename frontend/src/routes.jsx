import React from 'react';
import { useLocation, useNavigate, useParams } from 'react-router';
import { Building2, FileText, ClipboardCheck, ShieldCheck, ListTree, Tags, Inbox, History, KeyRound, Users } from 'lucide-react';
import CustomerPage from './pages/CustomerPage';
import ServiceCatalogPage from './pages/ServiceCatalogPage';
import PriceListPage from './pages/PriceListPage';
import ContractPage from './pages/ContractPage';
import ContractListPage from './pages/ContractListPage';
import ApprovalInboxPage from './pages/ApprovalInboxPage';
import ApprovalDetailPage from './pages/ApprovalDetailPage';
import ApprovalReviewPage from './pages/ApprovalReviewPage';
import ServiceRegistrationPage from './pages/ServiceRegistrationPage';
import ServiceRegistrationListPage from './pages/ServiceRegistrationListPage';
import SystemAuditLogPage from './pages/SystemAuditLogPage';
import RolePermissionsPage from './pages/RolePermissionsPage';
import UserManagementPage from './pages/UserManagementPage';
import { PERMISSIONS } from './services/permissions';

// DANH SÁCH TRANG DUY NHẤT của ứng dụng. Thêm một trang = thêm một mục vào mảng `routes`
// (và file trang trong src/pages/). Sidebar, header và router đều đọc từ đây, nên các PR thêm
// trang khác nhau không cùng sửa App.jsx hay Sidebar.jsx (TASK-01.4).
//
// Mỗi mục:
//   path     URL của trang (tiếng Việt không dấu, gạch ngang), ví dụ '/hop-dong'
//   label    tên hiện trên sidebar và breadcrumb (thuật ngữ trong CONTEXT.md)
//   section  nhóm trên sidebar, thường là tên Phòng ban
//   icon     icon từ lucide-react
//   element  component trang
//   hidden   true nếu trang chỉ mở từ trang khác, không hiện trên sidebar
//   requiredPermissions     mảng mã Quyền bắt buộc phải có đủ (AND) để thấy và truy cập trang
//   anyRequiredPermissions  mảng mã Quyền chỉ cần có ít nhất một quyền (OR) để truy cập trang

function CustomerRoute() {
  const navigate = useNavigate();
  return (
    <CustomerPage
      onCreateContractForCustomer={(customer) => navigate('/hop-dong/tao-moi', { state: { customer } })}
    />
  );
}

function ContractRoute() {
  const navigate = useNavigate();
  const location = useLocation();
  const { contractId } = useParams();
  return (
    <ContractPage
      key={contractId ?? 'create'}
      contractId={contractId}
      preSelectedCustomer={location.state?.customer}
      onBack={() => navigate('/hop-dong')}
      onSaved={(contract) => navigate(`/hop-dong/${contract.id}`, { replace: true })}
      onOpenCustomerDetail={(customer) => navigate(customer?.code
        ? `/khach-hang?id=${encodeURIComponent(customer.id)}`
        : '/khach-hang')}
    />
  );
}

export const routes = [
  // Khối Kinh doanh (PB-01, PB-02, PB-03)
  { path: '/khach-hang', label: 'Khách hàng', section: 'Kinh doanh', icon: Building2, requiredPermissions: [PERMISSIONS.CustomerView], element: <CustomerRoute /> },
  { path: '/hop-dong', label: 'Hợp đồng', section: 'Kinh doanh', icon: FileText, requiredPermissions: [PERMISSIONS.ContractView, PERMISSIONS.ContractList], element: <ContractListPage /> },
  { path: '/hop-dong/tao-moi', label: 'Tạo hợp đồng', section: 'Kinh doanh', hidden: true, requiredPermissions: [PERMISSIONS.ContractCreate], element: <ContractRoute /> },
  { path: '/hop-dong/:contractId', label: 'Chi tiết hợp đồng', section: 'Kinh doanh', hidden: true, requiredPermissions: [PERMISSIONS.ContractView], element: <ContractRoute /> },

  { path: '/bang-gia', label: 'Bảng giá', section: 'Kinh doanh', icon: Tags, requiredPermissions: [PERMISSIONS.PriceListView], element: <PriceListPage /> },
  { path: '/bang-gia/tao-moi', label: 'Tạo bảng giá', section: 'Kinh doanh', hidden: true, requiredPermissions: [PERMISSIONS.PriceListCreate], element: <PriceListPage /> },
  { path: '/bang-gia/:priceListId', label: 'Chi tiết bảng giá', section: 'Kinh doanh', hidden: true, requiredPermissions: [PERMISSIONS.PriceListView], element: <PriceListPage /> },

  // Khối Phê duyệt (PB-04, PB-05, PB-06)
  { path: '/ho-so-cho-duyet', label: 'Hồ sơ chờ duyệt', section: 'Phê duyệt', icon: ClipboardCheck, requiredPermissions: [PERMISSIONS.ApprovalView], element: <ApprovalInboxPage /> },
  { path: '/ho-so-cho-duyet/:instanceId', label: 'Chi tiết hồ sơ', section: 'Phê duyệt', hidden: true, anyRequiredPermissions: [PERMISSIONS.ApprovalView, PERMISSIONS.ContractView, PERMISSIONS.PriceListView], element: <ApprovalDetailPage /> },
  { path: '/phe-duyet-ho-so', label: 'Thẩm định & Phê duyệt', section: 'Phê duyệt', icon: ShieldCheck, requiredPermissions: [PERMISSIONS.ApprovalView, PERMISSIONS.ApprovalReview], element: <ApprovalReviewPage /> },

  // Khối Quản trị hệ thống (PB-09, PB-10, PB-19)
  { path: '/danh-muc-dich-vu', label: 'Danh mục dịch vụ', section: 'Quản trị hệ thống', icon: ListTree, requiredPermissions: [PERMISSIONS.ServiceCatalogView], element: <ServiceCatalogPage /> },
  { path: '/nguoi-dung', label: 'Người dùng', section: 'Quản trị hệ thống', icon: Users, requiredPermissions: [PERMISSIONS.UserView], element: <UserManagementPage /> },
  { path: '/vai-tro-phan-quyen', label: 'Vai trò và phân quyền', section: 'Quản trị hệ thống', icon: KeyRound, requiredPermissions: [PERMISSIONS.RoleView], element: <RolePermissionsPage /> },
  { path: '/nhat-ky-he-thong', label: 'Nhật ký hệ thống', section: 'Quản trị hệ thống', icon: History, requiredPermissions: [PERMISSIONS.AuditLogView], element: <SystemAuditLogPage /> },

  // Đăng ký sử dụng dịch vụ (PB-52): trang tiếp nhận cho Kinh doanh
  { path: '/yeu-cau-dang-ky', label: 'Yêu cầu đăng ký dịch vụ', section: 'Kinh doanh', icon: Inbox, requiredPermissions: [PERMISSIONS.CustomerView], element: <ServiceRegistrationListPage /> },
];

// Trang công khai: không cần đăng nhập, không nằm trong khung ứng dụng nội bộ (sidebar, header).
// UC-51: Khách hàng gửi Yêu cầu đăng ký sử dụng dịch vụ khi chưa có tài khoản. Chuyển sang Cổng khách hàng
// khi TASK-24.1 có giao diện riêng.
export const publicRoutes = [
  {
    path: '/dang-ky-dich-vu',
    element: (
      <main className="min-h-screen bg-[#F8FAFC] px-4 py-8">
        <div className="mx-auto max-w-4xl"><ServiceRegistrationPage /></div>
      </main>
    ),
  },
];
