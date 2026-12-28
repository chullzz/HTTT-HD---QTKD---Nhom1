import React, { useEffect, useState } from 'react';
import { Link } from 'react-router';
import { Bell } from 'lucide-react';
import { fetchUnreadNotificationCount, NOTIFICATIONS_CHANGED_EVENT } from '../../services/notificationsApi';

const REFRESH_MS = 60_000;

export default function NotificationBell() {
  const [count, setCount] = useState(0);

  useEffect(() => {
    let cancelled = false;
    // Lỗi tải số chưa đọc không làm phiền người dùng; giữ số cũ và thử lại ở lượt sau.
    const load = () => fetchUnreadNotificationCount()
      .then((value) => { if (!cancelled) setCount(value); })
      .catch(() => {});
    load();
    const timer = setInterval(() => { if (!document.hidden) load(); }, REFRESH_MS);
    window.addEventListener(NOTIFICATIONS_CHANGED_EVENT, load);
    window.addEventListener('auth-changed', load);
    return () => {
      cancelled = true;
      clearInterval(timer);
      window.removeEventListener(NOTIFICATIONS_CHANGED_EVENT, load);
      window.removeEventListener('auth-changed', load);
    };
  }, []);

  return (
    <Link to="/thong-bao" title="Thông báo" aria-label={count > 0 ? `Thông báo, ${count} chưa đọc` : 'Thông báo'}
      className="text-[#475569] hover:text-[#0F172A] relative p-1 transition-colors">
      <Bell size={19} />
      {count > 0 && (
        <span className="absolute -top-1 -right-1.5 min-w-[18px] h-[18px] px-1 rounded-full bg-[#BE123C] text-white text-[11px] font-semibold leading-[18px] text-center tabular-nums">
          {count > 99 ? '99+' : count}
        </span>
      )}
    </Link>
  );
}
