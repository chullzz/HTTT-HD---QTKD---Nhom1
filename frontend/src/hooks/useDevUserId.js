import { useEffect, useState } from 'react';
import { getDevUserId } from '../services/api';

// Bộ chọn Người dùng có thể chọn vai mặc định sau khi trang đã gửi request đầu tiên.
export default function useDevUserId() {
  const [userId, setUserId] = useState(getDevUserId);
  useEffect(() => {
    const update = () => setUserId(getDevUserId());
    window.addEventListener('dev-user-changed', update);
    return () => window.removeEventListener('dev-user-changed', update);
  }, []);
  return userId;
}
