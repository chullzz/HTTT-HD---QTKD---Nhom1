import React from 'react';
import { useLocation, useNavigate } from 'react-router';
import { Building2, FileText } from 'lucide-react';
import CustomerPage from './pages/CustomerPage';
import ContractPage from './pages/ContractPage';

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

function CustomerRoute() {
  const navigate = useNavigate();
  return (
    <CustomerPage
      onCreateContractForCustomer={(customer) => navigate('/hop-dong', { state: { customer } })}
    />
  );
}

function ContractRoute() {
  const navigate = useNavigate();
  const location = useLocation();
  return (
    <ContractPage
      preSelectedCustomer={location.state?.customer}
      onOpenCustomerDetail={() => navigate('/khach-hang')}
    />
  );
}

export const routes = [
  { path: '/khach-hang', label: 'Khách hàng', section: 'Kinh doanh', icon: Building2, element: <CustomerRoute /> },
  { path: '/hop-dong', label: 'Hợp đồng', section: 'Kinh doanh', icon: FileText, element: <ContractRoute /> },
];

export const DEFAULT_PATH = routes[0].path;
