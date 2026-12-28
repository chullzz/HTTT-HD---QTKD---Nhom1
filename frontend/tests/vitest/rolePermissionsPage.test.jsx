import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import RolePermissionsPage from '../../src/pages/RolePermissionsPage';
import useAuthUser from '../../src/hooks/useAuthUser';
import { apiFetch, refreshAuthSession } from '../../src/services/api';

vi.mock('../../src/hooks/useAuthUser', () => ({ default: vi.fn() }));
vi.mock('../../src/services/feedback', () => ({ showToast: vi.fn() }));
vi.mock('../../src/services/api', () => ({
  apiFetch: vi.fn(),
  refreshAuthSession: vi.fn(),
}));

const sampleRoles = [
  {
    id: 'r-admin',
    code: 'QUAN_TRI',
    name: 'Quản trị hệ thống',
    description: 'Toàn quyền quản trị',
    userCount: 1,
    permissionCodes: ['Role.View', 'Role.Manage'],
  },
  {
    id: 'r-sales',
    code: 'NV_KINH_DOANH',
    name: 'Nhân viên Kinh doanh',
    description: 'Lập hồ sơ khách hàng và hợp đồng',
    userCount: 2,
    permissionCodes: ['Customer.View'],
  },
];

const samplePermissions = ['Role.View', 'Role.Manage', 'Customer.View'];

afterEach(cleanup);

describe('RolePermissionsPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    useAuthUser.mockReturnValue({
      user: { id: 'u-1', roleCode: 'QUAN_TRI', permissions: ['Role.View', 'Role.Manage'] },
      can: (perm) => ['Role.View', 'Role.Manage'].includes(perm),
    });
    apiFetch.mockImplementation((url, options) => {
      if (url === '/api/v1/roles' && !options?.method) return Promise.resolve(sampleRoles);
      if (url === '/api/v1/permissions') return Promise.resolve(samplePermissions);
      return Promise.resolve({});
    });
    refreshAuthSession.mockResolvedValue(true);
  });

  it('loads roles, toggles between editor and 6-department matrix tab', async () => {
    render(<RolePermissionsPage />);

    await waitFor(() => expect(screen.getAllByText('Quản trị hệ thống').length).toBeGreaterThan(0));
    expect(screen.getByText('Nhân viên Kinh doanh')).toBeTruthy();

    fireEvent.click(screen.getByRole('tab', { name: /Ma trận 6 Phòng ban/ }));
    expect(screen.getByRole('tabpanel')).toBeTruthy();

    fireEvent.click(screen.getByRole('tab', { name: /Cấu hình Vai trò/ }));
    expect(screen.getByText('Ma trận chức năng được phép')).toBeTruthy();
  });

  it('saves updated role and refreshes auth session when editing own role', async () => {
    apiFetch.mockImplementation((url, options) => {
      if (url === '/api/v1/roles' && !options?.method) return Promise.resolve(sampleRoles);
      if (url === '/api/v1/permissions') return Promise.resolve(samplePermissions);
      if (url === '/api/v1/roles/r-admin' && options?.method === 'PUT') {
        return Promise.resolve({ ...sampleRoles[0], name: 'Quản trị cấp cao' });
      }
      return Promise.resolve({});
    });

    render(<RolePermissionsPage />);
    await waitFor(() => expect(screen.getByDisplayValue('Quản trị hệ thống')).toBeTruthy());

    fireEvent.change(screen.getByDisplayValue('Quản trị hệ thống'), {
      target: { value: 'Quản trị cấp cao' },
    });
    fireEvent.click(screen.getByRole('button', { name: /Lưu thay đổi/ }));

    await waitFor(() => expect(refreshAuthSession).toHaveBeenCalledTimes(1));
  });

  it('shows ApprovalImpactModal when server returns 409 with affectedDocuments', async () => {
    apiFetch.mockImplementation((url, options) => {
      if (url === '/api/v1/roles' && !options?.method) return Promise.resolve(sampleRoles);
      if (url === '/api/v1/permissions') return Promise.resolve(samplePermissions);
      if (url === '/api/v1/roles/r-admin' && options?.method === 'PUT') {
        const err = new Error('Có hồ sơ chờ duyệt bị ảnh hưởng');
        err.status = 409;
        err.payload = {
          detail: 'Có 1 hồ sơ bị ảnh hưởng',
          affectedDocuments: [
            {
              approvalInstanceId: 'inst-1',
              documentType: 'Contract',
              stepName: 'Ban Giám đốc',
              hasOtherApprover: true,
            },
          ],
        };
        return Promise.reject(err);
      }
      return Promise.resolve({});
    });

    render(<RolePermissionsPage />);
    await waitFor(() => expect(screen.getByDisplayValue('Quản trị hệ thống')).toBeTruthy());

    fireEvent.change(screen.getByDisplayValue('Quản trị hệ thống'), {
      target: { value: 'Quản trị sửa' },
    });
    fireEvent.click(screen.getByRole('button', { name: /Lưu thay đổi/ }));

    await waitFor(() => expect(screen.getByText('Ảnh hưởng đến Hồ sơ đang chờ duyệt')).toBeTruthy());
    expect(screen.getByText('Ban Giám đốc', { selector: 'td' })).toBeTruthy();
    expect(screen.getByText('Có người duyệt khác')).toBeTruthy();
  });

  it('renders read-only banner when user lacks Role.Manage permission', async () => {
    useAuthUser.mockReturnValue({
      user: { id: 'u-2', roleCode: 'NV_KINH_DOANH', permissions: ['Role.View'] },
      can: (perm) => perm === 'Role.View',
    });

    render(<RolePermissionsPage />);

    await waitFor(() => expect(screen.getByText('Chế độ chỉ đọc')).toBeTruthy());
    expect(screen.queryByRole('button', { name: /Tạo vai trò/ })).toBeNull();
    expect(screen.queryByRole('button', { name: /Lưu thay đổi/ })).toBeNull();
  });
});
