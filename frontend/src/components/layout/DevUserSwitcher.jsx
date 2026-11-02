import React, { useEffect, useState } from 'react';
import { UserRound } from 'lucide-react';
import { apiFetch, getDevUserId, setDevUserId } from '../../services/api';

// Ô "Đang đóng vai" của đăng nhập giả Sprint 1: chọn người dùng mẫu để thao tác thay họ.
// Đổi vai thì tải lại trang để mọi màn hình lấy dữ liệu theo người dùng mới.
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
    return <span className="text-[#BE123C] text-xs font-medium">{error}</span>;
  }

  return (
    <label className="flex items-center gap-2 text-[#475569]">
      <UserRound size={17} />
      <span className="font-medium whitespace-nowrap">Đang đóng vai</span>
      <select
        value={selectedId}
        onChange={handleChange}
        className="h-9 rounded-md border border-[#E2E8F0] bg-white px-2 text-sm text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-[#0F766E]"
      >
        {users.map((u) => (
          <option key={u.id} value={u.id}>
            {u.fullName} · {u.roleName}
          </option>
        ))}
      </select>
    </label>
  );
}
