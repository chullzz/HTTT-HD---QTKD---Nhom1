import { apiFetch } from './api.js';

const ENDPOINT = '/api/v1/notifications';

// Chuông trên Header nghe sự kiện này để số chưa đọc luôn khớp với trang Thông báo.
export const NOTIFICATIONS_CHANGED_EVENT = 'notifications-changed';

export const announceNotificationsChanged = () => window.dispatchEvent(new Event(NOTIFICATIONS_CHANGED_EVENT));

export function fetchNotifications({ page = 1, pageSize = 20, unreadOnly = false } = {}) {
  return apiFetch(`${ENDPOINT}?${new URLSearchParams({ page, pageSize, unreadOnly })}`);
}

export async function fetchUnreadNotificationCount() {
  return (await apiFetch(`${ENDPOINT}/unread-count`)).count;
}

export async function markNotificationRead(id) {
  await apiFetch(`${ENDPOINT}/${encodeURIComponent(id)}/read`, { method: 'POST' });
  announceNotificationsChanged();
}

export async function markAllNotificationsRead() {
  await apiFetch(`${ENDPOINT}/read-all`, { method: 'POST' });
  announceNotificationsChanged();
}
