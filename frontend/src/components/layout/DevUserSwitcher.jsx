import React, { useEffect, useState } from 'react';
import { apiFetch, getDevUserId } from '../../services/api';
import { MOCK_USERS, switchCurrentUser } from '../../services/approvalStore';

function initials(fullName) {
  const words = fullName.trim().split(/\s+/);
  return (words.length > 1 ? words[words.length - 2][0] + words[words.length - 1][0] : words[0][0]).toUpperCase();
}

// Khối người dùng ở chân sidebar (DESIGN.md: User Anchor) kèm ô "Đang đóng vai" của đăng nhập giả
// Sprint 1. Đổi vai thì tải lại trang để mọi màn hình lấy dữ liệu theo người dùng mới.
// Đăng nhập giả chỉ bật ở môi trường dev (hiến chương & docs/deferred.md); bản production không
// khởi tạo mock, không gọi endpoint dev và không hiện ô chọn vai.
// Sprint 2 (PB-07): thay bằng đăng nhập thật, chỉ hiện người đã đăng nhập.
export default function DevUserSwitcher() {
  const isDev = import.meta.env.DEV;
  const [users, setUsers] = useState(isDev ? MOCK_USERS : []);
  const [selectedId, setSelectedId] = useState(isDev ? (getDevUserId() ?? MOCK_USERS[3].id) : null);

  useEffect(() => {
    if (!isDev) return;
    apiFetch('/api/dev/users')
      .then((list) => {
        if (Array.isArray(list) && list.length > 0) {
          setUsers(list);
          if (!list.some((u) => u.id === getDevUserId())) {
            // Đồng bộ người dùng cho mọi màn hình, không chỉ đổi nhãn ở sidebar
            switchCurrentUser(list[0].id);
            setSelectedId(list[0].id);
          }
        }
      })
      .catch(() => {
        // Fallback dùng mock users khi backend không chạy
        if (!getDevUserId()) {
          switchCurrentUser(MOCK_USERS[3].id);
          setSelectedId(MOCK_USERS[3].id);
        }
      });
  }, [isDev]);

  // Đồng bộ nhãn sidebar khi màn hình khác đổi vai (ví dụ nút "Chuyển nhanh sang…" ở trang duyệt)
  useEffect(() => {
    if (!isDev) return;
    const handleDevUserChange = (event) => {
      setSelectedId(event.detail || getDevUserId());
    };
    window.addEventListener('dev-user-changed', handleDevUserChange);
    return () => window.removeEventListener('dev-user-changed', handleDevUserChange);
  }, [isDev]);

  const handleChange = (event) => {
    const newId = event.target.value;
    switchCurrentUser(newId);
    setSelectedId(newId);
    window.location.reload();
  };

  // Ngoài dev chưa có đăng nhập thật (PB-07): không hiển thị người dùng giả
  if (!isDev) return null;

  const current = users.find((u) => u.id === selectedId) || users[0];

  return (
    <div className="flex flex-col gap-2">
      {current && (
        <div className="flex items-center gap-3">
          <div className="w-9 h-9 rounded bg-[#F1F5F9] border border-[#E2E8F0] flex items-center justify-center text-[#0F766E] font-bold text-xs tracking-wider shrink-0">
            {initials(current.fullName)}
          </div>
          <div className="min-w-0">
            <p className="text-sm font-semibold text-[#0F172A] leading-tight truncate">{current.fullName}</p>
            <p className="text-xs text-[#475569] truncate">{current.roleName}</p>
          </div>
        </div>
      )}
      <label className="flex flex-col gap-1 text-xs text-[#64748B]">
        <span className="font-medium">Đang đóng vai (chỉ môi trường dev)</span>
        <select
          value={selectedId}
          onChange={handleChange}
          className="h-8 w-full rounded-md border border-[#E2E8F0] bg-white px-2 text-xs text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0F766E]"
        >
          {users.map((u) => (
            <option key={u.id} value={u.id}>
              {u.fullName} · {u.roleName}
            </option>
          ))}
        </select>
      </label>
    </div>
  );
}
