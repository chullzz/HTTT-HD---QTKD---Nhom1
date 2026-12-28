import React from 'react';
import { useLocation, useNavigate, useParams } from 'react-router';
import { Building2, FileText, FileCog, ClipboardCheck, ListTree, Tags, Inbox, History, KeyRound, Users, Workflow, Receipt, PackageCheck, MessageSquareMore, Wallet, FolderSearch, PenTool } from 'lucide-react';
import CustomerPage from './pages/CustomerPage';
import ServiceCatalogPage from './pages/ServiceCatalogPage';
import DocumentTypePage from './pages/DocumentTypePage';
import WorkflowPage from './pages/WorkflowPage';
import PriceListPage from './pages/PriceListPage';
import PaymentSheetPage from './pages/PaymentSheetPage';
import ReceivableDetailPage from './pages/ReceivableDetailPage';
import ReceivablesPage from './pages/ReceivablesPage';
import ReceivableReconciliationRequestsPage from './pages/ReceivableReconciliationRequestsPage';
import ContractPage from './pages/ContractPage';
import AddendumCreatePage from './pages/AddendumCreatePage';
import ContractListPage from './pages/ContractListPage';
import ProductionVolumePage from './pages/ProductionVolumePage';
import ProductionReconciliationPage from './pages/ProductionReconciliationPage';
import ApprovalInboxPage from './pages/ApprovalInboxPage';
import ApprovalDetailPage from './pages/ApprovalDetailPage';
import ServiceRegistrationPage from './pages/ServiceRegistrationPage';
import ServiceRegistrationListPage from './pages/ServiceRegistrationListPage';
import SystemAuditLogPage from './pages/SystemAuditLogPage';
import RolePermissionsPage from './pages/RolePermissionsPage';
import UserManagementPage from './pages/UserManagementPage';
import ChangePasswordPage from './pages/ChangePasswordPage';
import SigningSessionPage from './pages/SigningSessionPage';
import PendingSigningPage from './pages/PendingSigningPage';
import NotificationsPage from './pages/NotificationsPage';
import CustomerDocumentsPage from './pages/CustomerDocumentsPage';
import { PERMISSIONS } from './services/permissions';
import CustomerPortalLayout from './components/customer-portal/CustomerPortalLayout';
import CustomerLoginPage from './pages/customer-portal/CustomerLoginPage';
import CustomerRegisterPage from './pages/customer-portal/CustomerRegisterPage';
import CustomerActivatePage from './pages/customer-portal/CustomerActivatePage';
import CustomerDashboardPage from './pages/customer-portal/CustomerDashboardPage';
import CustomerContractsPage from './pages/customer-portal/CustomerContractsPage';
import CustomerPendingDocumentsPage from './pages/customer-portal/CustomerPendingDocumentsPage';
import CustomerPriceListsPage from './pages/customer-portal/CustomerPriceListsPage';
import CustomerProductionVolumesPage from './pages/customer-portal/CustomerProductionVolumesPage';
import CustomerPaymentSheetsPage from './pages/customer-portal/CustomerPaymentSheetsPage';
import CustomerReceivablesPage from './pages/customer-portal/CustomerReceivablesPage';
import CustomerSigningPage from './pages/customer-portal/CustomerSigningPage';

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
      onOpenContract={(id) => navigate(`/hop-dong/${id}`)}
      onCreateAddendum={() => navigate(`/hop-dong/${contractId}/phu-luc/tao-moi`)}
      onEditAddendum={(id) => navigate(`/hop-dong/${id}/phu-luc/chinh-sua`)}
    />
  );
}

function AddendumCreateRoute() {
  const navigate = useNavigate();
  const { contractId } = useParams();
  return (
    <AddendumCreatePage
      contractId={contractId}
      onBack={() => navigate(`/hop-dong/${contractId}`)}
      onSaved={(addendum) => navigate(`/hop-dong/${addendum.id}`, { replace: true })}
    />
  );
}

function AddendumEditRoute() {
  const navigate = useNavigate();
  const { contractId } = useParams();
  return (
    <AddendumCreatePage
      addendumId={contractId}
      onBack={() => navigate(`/hop-dong/${contractId}`)}
      onSaved={(addendum) => navigate(`/hop-dong/${addendum.id}`, { replace: true })}
    />
  );
}

export const routes = [
  // Khối Kinh doanh (PB-01, PB-02, PB-03)
  { path: '/khach-hang', label: 'Khách hàng', section: 'Kinh doanh', icon: Building2, requiredPermissions: [PERMISSIONS.CustomerView], element: <CustomerRoute /> },
  { path: '/hop-dong', label: 'Hợp đồng', section: 'Kinh doanh', icon: FileText, requiredPermissions: [PERMISSIONS.ContractView, PERMISSIONS.ContractList], element: <ContractListPage /> },
  { path: '/hop-dong/tao-moi', label: 'Tạo hợp đồng', section: 'Kinh doanh', hidden: true, requiredPermissions: [PERMISSIONS.ContractCreate], element: <ContractRoute /> },
  { path: '/hop-dong/:contractId', label: 'Chi tiết hợp đồng', section: 'Kinh doanh', hidden: true, requiredPermissions: [PERMISSIONS.ContractView], element: <ContractRoute /> },
  { path: '/hop-dong/:contractId/phu-luc/tao-moi', label: 'Tạo phụ lục', section: 'Kinh doanh', hidden: true, requiredPermissions: [PERMISSIONS.ContractView, PERMISSIONS.AmendmentCreate], element: <AddendumCreateRoute /> },
  { path: '/hop-dong/:contractId/phu-luc/chinh-sua', label: 'Chỉnh sửa phụ lục', section: 'Kinh doanh', hidden: true, requiredPermissions: [PERMISSIONS.ContractView, PERMISSIONS.AmendmentUpdate], element: <AddendumEditRoute /> },

  { path: '/bang-gia', label: 'Bảng giá', section: 'Kinh doanh', icon: Tags, requiredPermissions: [PERMISSIONS.PriceListView], element: <PriceListPage /> },
  { path: '/bang-gia/tao-moi', label: 'Tạo bảng giá', section: 'Kinh doanh', hidden: true, requiredPermissions: [PERMISSIONS.PriceListCreate], element: <PriceListPage /> },
  { path: '/bang-gia/:priceListId', label: 'Chi tiết bảng giá', section: 'Kinh doanh', hidden: true, requiredPermissions: [PERMISSIONS.PriceListView], element: <PriceListPage /> },

  // Khối Khai thác: Ghi nhận sản lượng thực tế (PB-35, UC-33), Đối soát và Khóa kỳ sản lượng (PB-38, PB-39)
  { path: '/san-luong', label: 'Ghi nhận sản lượng', section: 'Khai thác', icon: PackageCheck, requiredPermissions: [PERMISSIONS.VolumeView], element: <ProductionVolumePage /> },
  { path: '/doi-soat-san-luong', label: 'Đối soát và khóa kỳ', section: 'Khai thác', icon: ClipboardCheck, requiredPermissions: [PERMISSIONS.VolumeView], element: <ProductionReconciliationPage /> },

  // Khối Kế toán (PB-40, UC-38; PB-46, UC-44; PB-64, UC-63)
  { path: '/bang-thanh-toan', label: 'Bảng thanh toán', section: 'Kế toán', icon: Receipt, requiredPermissions: [PERMISSIONS.SettlementView], element: <PaymentSheetPage /> },
  { path: '/bang-thanh-toan/lap-moi', label: 'Lập bảng thanh toán', section: 'Kế toán', hidden: true, requiredPermissions: [PERMISSIONS.SettlementCreate], element: <PaymentSheetPage /> },
  { path: '/bang-thanh-toan/:paymentSheetId', label: 'Chi tiết bảng thanh toán', section: 'Kế toán', hidden: true, requiredPermissions: [PERMISSIONS.SettlementView], element: <PaymentSheetPage /> },
  { path: '/cong-no', label: 'Theo dõi công nợ', section: 'Kế toán', icon: Wallet, requiredPermissions: [PERMISSIONS.SettlementView], element: <ReceivablesPage /> },
  { path: '/cong-no/:receivableId', label: 'Chi tiết công nợ', section: 'Kế toán', hidden: true, requiredPermissions: [PERMISSIONS.SettlementView], element: <ReceivableDetailPage /> },
  { path: '/doi-chieu-cong-no', label: 'Đối chiếu công nợ KH', section: 'Kế toán', icon: MessageSquareMore, requiredPermissions: [PERMISSIONS.SettlementView], element: <ReceivableReconciliationRequestsPage /> },

  // Khối Phê duyệt (PB-04, PB-05, PB-06)
  { path: '/ho-so-cho-duyet', label: 'Hồ sơ chờ duyệt', section: 'Phê duyệt', icon: ClipboardCheck, requiredPermissions: [PERMISSIONS.ApprovalView], element: <ApprovalInboxPage /> },
  { path: '/ho-so-cho-duyet/:instanceId', label: 'Chi tiết hồ sơ', section: 'Phê duyệt', hidden: true, anyRequiredPermissions: [PERMISSIONS.ApprovalView, PERMISSIONS.ContractView, PERMISSIONS.PriceListView, PERMISSIONS.SettlementView], element: <ApprovalDetailPage /> },

  // Lối vào ký của Ban Giám đốc (UC-17 bước 1)
  { path: '/ky-dien-tu', label: 'Hồ sơ chờ ký', section: 'Phê duyệt', icon: PenTool, requiredPermissions: [PERMISSIONS.ApprovalApprove], element: <PendingSigningPage /> },

  // Khối Quản trị hệ thống (PB-09, PB-10, PB-19)
  { path: '/danh-muc-dich-vu', label: 'Danh mục dịch vụ', section: 'Quản trị hệ thống', icon: ListTree, requiredPermissions: [PERMISSIONS.ServiceCatalogView], element: <ServiceCatalogPage /> },
  { path: '/loai-ho-so', label: 'Loại hồ sơ', section: 'Quản trị hệ thống', icon: FileCog, requiredPermissions: [PERMISSIONS.SystemManage], element: <DocumentTypePage /> },
  { path: '/quy-trinh-phe-duyet', label: 'Quy trình phê duyệt', section: 'Quản trị hệ thống', icon: Workflow, requiredPermissions: [PERMISSIONS.SystemManage], element: <WorkflowPage /> },
  { path: '/nguoi-dung', label: 'Người dùng', section: 'Quản trị hệ thống', icon: Users, requiredPermissions: [PERMISSIONS.UserView], element: <UserManagementPage /> },
  { path: '/vai-tro-phan-quyen', label: 'Vai trò và phân quyền', section: 'Quản trị hệ thống', icon: KeyRound, requiredPermissions: [PERMISSIONS.RoleView], element: <RolePermissionsPage /> },
  { path: '/nhat-ky-he-thong', label: 'Nhật ký hệ thống', section: 'Quản trị hệ thống', icon: History, requiredPermissions: [PERMISSIONS.AuditLogView], element: <SystemAuditLogPage /> },

  // Đăng ký sử dụng dịch vụ (PB-52): trang tiếp nhận cho Kinh doanh
  { path: '/yeu-cau-dang-ky', label: 'Yêu cầu đăng ký dịch vụ', section: 'Kinh doanh', icon: Inbox, requiredPermissions: [PERMISSIONS.CustomerView], element: <ServiceRegistrationListPage /> },

  // Tra cứu hồ sơ theo Khách hàng (đề bài mục 4.1): backend tự ẩn nhóm hồ sơ mà người xem không có quyền.
  // Đặt sau các trang nghiệp vụ để không thành trang mặc định sau đăng nhập của Pháp chế, Kế toán, Ban Giám đốc.
  { path: '/ho-so-khach-hang', label: 'Hồ sơ theo khách hàng', section: 'Kinh doanh', icon: FolderSearch, anyRequiredPermissions: [PERMISSIONS.CustomerView, PERMISSIONS.ContractView, PERMISSIONS.SettlementView], element: <CustomerDocumentsPage /> },

  // Tài khoản cá nhân (PB-26, UC-24): mọi Người dùng đã đăng nhập đều đổi được mật khẩu của mình.
  { path: '/doi-mat-khau', label: 'Đổi mật khẩu', section: 'Tài khoản', hidden: true, icon: KeyRound, element: <ChangePasswordPage /> },

  // Thông báo (đề bài mục 4.9): mở từ chuông trên Header, mọi Người dùng xem thông báo của mình.
  { path: '/thong-bao', label: 'Thông báo', section: 'Tài khoản', hidden: true, element: <NotificationsPage /> },

  // Ký điện tử nội bộ (PB-19, UC-17, TASK-65): màn hình dùng chung Trình xem & Ký điện tử PDF.
  {
    path: '/ky-dien-tu/xem-truoc',
    label: 'Trình xem và ký điện tử',
    section: 'Phê duyệt',
    hidden: true,
    anyRequiredPermissions: [
      PERMISSIONS.ApprovalApprove,
      PERMISSIONS.ApprovalView,
      PERMISSIONS.ContractView,
      PERMISSIONS.AmendmentView,
      PERMISSIONS.SettlementView,
    ],
    element: <SigningSessionPage previewMode />,
  },
  {
    path: '/ky-dien-tu/:sessionId',
    label: 'Ký điện tử hồ sơ',
    section: 'Phê duyệt',
    hidden: true,
    anyRequiredPermissions: [
      PERMISSIONS.ApprovalApprove,
      PERMISSIONS.ApprovalView,
      PERMISSIONS.ContractView,
      PERMISSIONS.AmendmentView,
      PERMISSIONS.SettlementView,
    ],
    element: <SigningSessionPage />,
  },
];

// Trang công khai và Cổng khách hàng (UC-51, TASK-24.1, PB-07): không nằm trong khung ứng dụng nội bộ.
export const publicRoutes = [
  {
    path: '/dang-ky-dich-vu',
    element: (
      <CustomerPortalLayout>
        <div className="mx-auto max-w-4xl">
          <ServiceRegistrationPage />
        </div>
      </CustomerPortalLayout>
    ),
  },
  { path: '/cong-khach-hang', element: <CustomerDashboardPage /> },
  { path: '/cong-khach-hang/hop-dong', element: <CustomerContractsPage /> },
  { path: '/cong-khach-hang/hop-dong/:contractId', element: <CustomerContractsPage /> },
  { path: '/cong-khach-hang/ho-so-cho-xu-ly', element: <CustomerPendingDocumentsPage /> },
  { path: '/cong-khach-hang/ho-so-cho-xu-ly/:documentType/:documentId', element: <CustomerPendingDocumentsPage /> },
  { path: '/cong-khach-hang/bang-gia', element: <CustomerPriceListsPage /> },
  { path: '/cong-khach-hang/bang-gia/:priceListId', element: <CustomerPriceListsPage /> },
  { path: '/cong-khach-hang/san-luong', element: <CustomerProductionVolumesPage /> },
  { path: '/cong-khach-hang/san-luong/:periodId', element: <CustomerProductionVolumesPage /> },
  { path: '/cong-khach-hang/bang-thanh-toan', element: <CustomerPaymentSheetsPage /> },
  { path: '/cong-khach-hang/bang-thanh-toan/:paymentSheetId', element: <CustomerPaymentSheetsPage /> },
  { path: '/cong-khach-hang/cong-no', element: <CustomerReceivablesPage /> },
  { path: '/cong-khach-hang/cong-no/:receivableId', element: <CustomerReceivablesPage /> },
  { path: '/cong-khach-hang/ky-dien-tu/xem-truoc', element: <CustomerSigningPage previewMode /> },
  { path: '/cong-khach-hang/ky-dien-tu/:sessionId', element: <CustomerSigningPage /> },
  { path: '/cong-khach-hang/dang-nhap', element: <CustomerLoginPage /> },
  { path: '/cong-khach-hang/dang-ky', element: <CustomerRegisterPage /> },
  { path: '/cong-khach-hang/kich-hoat', element: <CustomerActivatePage /> },
];
