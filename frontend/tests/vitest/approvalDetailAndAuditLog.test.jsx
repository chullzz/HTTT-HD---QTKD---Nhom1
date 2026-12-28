import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import ApprovalDetailPage from '../../src/pages/ApprovalDetailPage';
import SystemAuditLogPage from '../../src/pages/SystemAuditLogPage';
import { apiFetch } from '../../src/services/api';

vi.mock('../../src/services/feedback', () => ({ showToast: vi.fn() }));
vi.mock('../../src/services/api', () => ({
  apiFetch: vi.fn(),
  apiDownload: vi.fn(),
  getDevUserId: () => 'admin-1',
}));

afterEach(cleanup);

describe('ApprovalDetailPage (TASK-61 additions)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('shows workflow version and sends trimmed optional approve note', async () => {
    const detailPayload = {
      instanceId: 'inst-1',
      documentType: 'Addendum',
      documentTypeName: 'Phụ lục hợp đồng',
      documentCode: 'HD-2026-0001-PL01',
      documentName: 'Gia hạn thời hạn',
      isActionable: true,
      statusMessage: '',
      fields: [{ label: 'Nội dung', value: 'Gia hạn thêm 6 tháng' }],
      attachments: [],
      tables: [],
      previousRounds: [],
      currentRound: {
        instanceId: 'inst-1',
        status: 'Running',
        workflowVersionNumber: 2,
        submittedByName: 'Nguyễn Minh Anh',
        submittedAtUtc: '2026-12-20T03:00:00Z',
        steps: [
          {
            orderNo: 1,
            name: 'Ban Giám đốc',
            status: 'InProgress',
            approverNames: ['Hoàng Đức Hùng'],
          },
        ],
      },
    };

    apiFetch.mockImplementation((url, options) => {
      if (url === '/api/v1/approvals/inst-1' && !options?.method) return Promise.resolve(detailPayload);
      if (url === '/api/v1/approvals/inst-1/decision' && options?.method === 'POST') return Promise.resolve(null);
      return Promise.resolve(null);
    });

    render(
      <MemoryRouter initialEntries={['/ho-so-cho-duyet/inst-1']}>
        <Routes>
          <Route path="/ho-so-cho-duyet/:instanceId" element={<ApprovalDetailPage />} />
        </Routes>
      </MemoryRouter>,
    );

    await waitFor(() => expect(screen.getByText(/Quy trình v2/)).toBeTruthy());

    fireEvent.click(screen.getByRole('button', { name: 'Đồng ý' }));
    fireEvent.change(screen.getByPlaceholderText(/Nhập ý kiến hoặc lưu ý/), {
      target: { value: '  Đồng ý gia hạn  ' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Xác nhận Đồng ý' }));

    await waitFor(() =>
      expect(apiFetch).toHaveBeenCalledWith(
        '/api/v1/approvals/inst-1/decision',
        expect.objectContaining({
          method: 'POST',
          body: JSON.stringify({ decision: 'Approve', reason: 'Đồng ý gia hạn' }),
        }),
      ),
    );
  });
});

describe('SystemAuditLogPage (TASK-61 additions)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('displays addendum Vietnamese action labels and parses before/after diff in modal', async () => {
    const logItem = {
      id: 'log-1',
      userId: 'u-1',
      userFullName: 'Hoàng Đức Hùng',
      userEmail: 'duchung@abc.local',
      action: 'ApplyAddendum',
      entityType: 'Addendum',
      entityId: 'add-1',
      entityCode: 'HD-2026-0001-PL01',
      statusBefore: 'Approved',
      statusAfter: 'Active',
      note: 'Áp dụng phụ lục',
      createdAt: '2026-12-20T03:00:00Z',
      changesJson: JSON.stringify({
        before: { endDate: '2026-12-31' },
        after: { endDate: '2027-06-30' },
      }),
    };

    apiFetch.mockImplementation((url) => {
      if (url === '/api/v1/audit-logs/metadata') {
        return Promise.resolve({
          actions: ['ApplyAddendum', 'SkipAddendumChange'],
          entityTypes: ['Addendum'],
          users: [],
        });
      }
      if (url === '/api/v1/audit-logs/log-1') return Promise.resolve(logItem);
      return Promise.resolve({ items: [logItem], totalCount: 1, totalPages: 1, page: 1 });
    });

    render(
      <MemoryRouter>
        <SystemAuditLogPage />
      </MemoryRouter>,
    );

    await waitFor(() => expect(screen.getAllByText('Áp dụng phụ lục vào hợp đồng gốc').length).toBeGreaterThan(0));
    expect(screen.getByText('Bỏ qua thay đổi phụ lục')).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'Chi tiết' }));

    await waitFor(() => expect(screen.getByText('2026-12-31')).toBeTruthy());
    expect(screen.getByText('2027-06-30')).toBeTruthy();
    expect(screen.getByText('endDate')).toBeTruthy();
  });
});
