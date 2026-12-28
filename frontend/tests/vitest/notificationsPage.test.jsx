import React from 'react';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import NotificationBell from '../../src/components/layout/NotificationBell';
import NotificationsPage from '../../src/pages/NotificationsPage';
import { apiFetch } from '../../src/services/api';

vi.mock('../../src/services/api', async (importOriginal) => ({ ...(await importOriginal()), apiFetch: vi.fn() }));

let items;
beforeEach(() => {
  vi.resetAllMocks();
  items = [
    { id: 'n1', title: 'Phiên ký đang chờ bạn', message: 'HD-1', notificationType: 'SigningRequested', relatedEntityType: 'EsignSession', relatedEntityId: 's1', isRead: false, createdAt: '2026-12-28T02:00:00Z' },
    { id: 'n2', title: 'Bảng thanh toán đã duyệt', message: 'TT-1', notificationType: 'PaymentSheetApproved', relatedEntityType: 'PaymentSheet', relatedEntityId: 'p1', isRead: false, createdAt: '2026-12-27T02:00:00Z' },
  ];
  apiFetch.mockImplementation(async (url, options) => {
    if (url.endsWith('/unread-count')) return { count: items.filter((n) => !n.isRead).length };
    if (options?.method === 'POST') {
      items = items.map((n) => (url.endsWith('/read-all') || url.includes(`/${n.id}/`) ? { ...n, isRead: true } : n));
      return null;
    }
    const rows = items.filter((n) => !url.includes('unreadOnly=true') || !n.isRead);
    return { items: rows, totalCount: rows.length, page: 1, pageSize: 20, totalPages: 1 };
  });
});
afterEach(cleanup);

const open = () => render(
  <MemoryRouter initialEntries={['/thong-bao']}>
    <NotificationBell />
    <Routes>
      <Route path="/thong-bao" element={<NotificationsPage />} />
      <Route path="/ky-dien-tu/:id" element={<p>Trang ký</p>} />
    </Routes>
  </MemoryRouter>,
);

it('marks one as read and updates the bell', async () => {
  open();
  expect(await screen.findByRole('link', { name: 'Thông báo, 2 chưa đọc' })).toBeTruthy();
  fireEvent.click(await screen.findByRole('button', { name: 'Đánh dấu đã đọc: Bảng thanh toán đã duyệt' }));
  expect(await screen.findByRole('link', { name: 'Thông báo, 1 chưa đọc' })).toBeTruthy();
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Đánh dấu đã đọc: Bảng thanh toán đã duyệt' })).toBeNull());
});

it('marks all as read, then the unread filter is empty', async () => {
  open();
  await screen.findByText('Phiên ký đang chờ bạn');
  fireEvent.click(screen.getByRole('button', { name: 'Đánh dấu tất cả đã đọc' }));
  expect(await screen.findByRole('link', { name: 'Thông báo' })).toBeTruthy();
  fireEvent.click(screen.getByRole('button', { name: 'Chưa đọc' }));
  expect(await screen.findByText('Không còn thông báo chưa đọc.')).toBeTruthy();
});

it('opening a notification marks it read and goes to its page', async () => {
  open();
  fireEvent.click(await screen.findByRole('button', { name: 'Mở: Phiên ký đang chờ bạn' }));
  expect(await screen.findByText('Trang ký')).toBeTruthy();
  expect(apiFetch).toHaveBeenCalledWith('/api/v1/notifications/n1/read', { method: 'POST' });
});
