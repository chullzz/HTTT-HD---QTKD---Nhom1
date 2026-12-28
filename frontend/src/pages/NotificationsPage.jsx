import React, { useCallback, useEffect, useState } from 'react';
import { useNavigate } from 'react-router';
import { ArrowRight, Bell, Check, CheckCheck, RefreshCw } from 'lucide-react';
import Button from '../components/ui/Button';
import { EmptyState, ErrorState, LoadingState } from '../components/ui/ListState';
import { showToast } from '../services/feedback';
import { getNotificationPath } from '../services/notificationLinks';
import { announceNotificationsChanged, fetchNotifications, markAllNotificationsRead, markNotificationRead } from '../services/notificationsApi';

const formatDateTime = (value) =>
  new Date(value).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', dateStyle: 'short', timeStyle: 'short' });

const FILTERS = [
  { unreadOnly: false, label: 'Tất cả' },
  { unreadOnly: true, label: 'Chưa đọc' },
];

/** Thông báo của Người dùng đang đăng nhập (đề bài mục 4.9). */
export default function NotificationsPage() {
  const navigate = useNavigate();
  const [unreadOnly, setUnreadOnly] = useState(false);
  const [page, setPage] = useState(1);
  const [result, setResult] = useState(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [reload, setReload] = useState(0);

  const refresh = useCallback(() => setReload((n) => n + 1), []);

  useEffect(() => {
    let cancelled = false;
    setError('');
    fetchNotifications({ page, unreadOnly })
      .then((data) => {
        if (cancelled) return;
        // Đọc hết trang cuối khi đang lọc Chưa đọc thì trang đó không còn, lùi về trang còn dữ liệu.
        if (data.items.length === 0 && page > 1) setPage(Math.max(data.totalPages, 1));
        else setResult(data);
        announceNotificationsChanged();
      })
      .catch((err) => { if (!cancelled) setError(err.message || 'Vui lòng thử lại.'); });
    return () => { cancelled = true; };
  }, [page, unreadOnly, reload]);

  const changeFilter = (value) => {
    if (value === unreadOnly) return;
    setResult(null);
    setPage(1);
    setUnreadOnly(value);
  };

  const run = async (action) => {
    setBusy(true);
    try {
      await action();
      refresh();
    } catch (err) {
      showToast({ type: 'error', title: 'Chưa đánh dấu đã đọc được', message: err.message });
    } finally {
      setBusy(false);
    }
  };

  const open = (item, path) => {
    // Không chặn việc mở hồ sơ khi đánh dấu đã đọc lỗi; Thông báo vẫn nằm ở mục Chưa đọc.
    if (!item.isRead) markNotificationRead(item.id).catch(() => {});
    navigate(path);
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <h1 className="text-2xl font-heading font-bold text-[#0F172A]">Thông báo</h1>
          <p className="text-sm text-[#475569] mt-1">Các việc và kết quả xử lý hồ sơ gửi tới bạn.</p>
        </div>
        <div className="flex gap-3">
          <Button variant="secondary" icon={RefreshCw} onClick={refresh}>Làm mới</Button>
          <Button variant="secondary" icon={CheckCheck} disabled={busy || !result?.items.length}
            onClick={() => run(markAllNotificationsRead)}>Đánh dấu tất cả đã đọc</Button>
        </div>
      </div>

      <div className="flex gap-2" role="group" aria-label="Lọc thông báo">
        {FILTERS.map((filter) => (
          <Button key={filter.label} size="sm" variant={filter.unreadOnly === unreadOnly ? 'primary' : 'secondary'}
            aria-pressed={filter.unreadOnly === unreadOnly} onClick={() => changeFilter(filter.unreadOnly)}>
            {filter.label}
          </Button>
        ))}
      </div>

      <div className="bg-white border border-[#E2E8F0] rounded-lg overflow-hidden">
        {error ? <ErrorState title="Không tải được thông báo" message={error} onRetry={refresh} />
          : !result ? <LoadingState message="Đang tải thông báo…" />
          : result.items.length === 0 ? (
            <EmptyState icon={Bell} title={unreadOnly ? 'Không còn thông báo chưa đọc.' : 'Bạn chưa có thông báo nào.'} />
          ) : (
            <ul className="divide-y divide-[#E2E8F0]">
              {result.items.map((item) => {
                const path = getNotificationPath(item);
                return (
                  <li key={item.id} className={`p-4 flex flex-col md:flex-row md:items-center gap-4 ${item.isRead ? '' : 'bg-[#F0FDFA]'}`}>
                    <div className="flex-1 min-w-0">
                      <div className="flex items-center gap-2">
                        {!item.isRead && <span className="w-2 h-2 rounded-full bg-[#0F766E] shrink-0" />}
                        <p className={`text-sm text-[#0F172A] break-words ${item.isRead ? 'font-medium' : 'font-bold'}`}>{item.title}</p>
                        {!item.isRead && <span className="sr-only">Chưa đọc</span>}
                      </div>
                      <p className="mt-1 text-sm text-[#475569] break-words">{item.message}</p>
                      <p className="mt-1 text-xs text-[#64748B] tabular-nums">{formatDateTime(item.createdAt)}</p>
                    </div>
                    <div className="flex gap-2 shrink-0">
                      {!item.isRead && (
                        <Button size="sm" variant="ghost" icon={Check} disabled={busy} aria-label={`Đánh dấu đã đọc: ${item.title}`}
                          onClick={() => run(() => markNotificationRead(item.id))}>Đánh dấu đã đọc</Button>
                      )}
                      {path && (
                        <Button size="sm" variant="secondary" icon={ArrowRight} aria-label={`Mở: ${item.title}`}
                          onClick={() => open(item, path)}>Mở</Button>
                      )}
                    </div>
                  </li>
                );
              })}
            </ul>
          )}
      </div>

      {result?.totalPages > 1 && (
        <nav aria-label="Phân trang thông báo" className="flex items-center justify-end gap-3 text-sm text-[#475569]">
          <Button size="sm" variant="secondary" disabled={page <= 1} onClick={() => setPage(page - 1)}>Trước</Button>
          <span className="tabular-nums">Trang {result.page}/{result.totalPages}</span>
          <Button size="sm" variant="secondary" disabled={page >= result.totalPages} onClick={() => setPage(page + 1)}>Sau</Button>
        </nav>
      )}
    </div>
  );
}
