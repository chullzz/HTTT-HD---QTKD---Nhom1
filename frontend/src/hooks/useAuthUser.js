import { useEffect, useState } from 'react';
import { getCurrentUser } from '../services/api';
import { hasPermission, hasRequiredPermissions } from '../services/permissions';

export default function useAuthUser() {
  const [user, setUser] = useState(getCurrentUser);

  useEffect(() => {
    const handleAuthChange = (event) => {
      setUser(event.detail?.user ?? getCurrentUser());
    };
    window.addEventListener('auth-changed', handleAuthChange);
    return () => window.removeEventListener('auth-changed', handleAuthChange);
  }, []);

  return {
    user,
    permissions: user?.permissions ?? [],
    can: (code) => hasPermission(user, code),
    canAll: (codes) => hasRequiredPermissions(user, codes),
  };
}
