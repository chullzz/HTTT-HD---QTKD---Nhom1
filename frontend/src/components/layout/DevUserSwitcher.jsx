import React, { useEffect, useState } from 'react';
import { apiFetch, getDevUserId, setDevUserId } from '../../services/api';

function initials(fullName) {
  const words = fullName.trim().split(/\s+/);
  return (words.length > 1 ? words[words.length - 2][0] + words[words.length - 1][0] : words[0][0]).toUpperCase();
}

// Khối người dùng ở chân sidebar (DESIGN.md: User Anchor) kèm ô "Đang đóng vai" của đăng nhập giả
// Sprint 1. Đổi vai thì tải lại trang để mọi màn hình lấy dữ liệu theo người dùng mới.
// Sprint 2 (PB-07): bỏ ô chọn, chỉ hiện người đã đăng nhập.
export default function DevUserSwitcher() {
  const [users, setUsers] = useState([]);
  const [selectedId, setSelectedId] = useState(getDevUserId() ?? '');
  const [error, setError] = useState(null);

  useEffect(() => {
    apiFetch('/api/dev/users')
      .then((list) => {
        setUsers(list);
        if (!list.some((u) => u.id === getDevUserId()) && list.length > 0) {
          setDevUserId(list[0].id);
          setSelectedId(list[0].id);
        }
      })
      .catch(() => setError('Không kết nối được backend'));
  }, []);

  const handleChange = (event) => {
    setDevUserId(event.target.value);
    window.location.reload();
  };

  if (error) {
    return <p className="text-[#BE123C] text-xs font-medium px-2">{error}</p>;
  }

  const current = users.find((u) => u.id === selectedId);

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
