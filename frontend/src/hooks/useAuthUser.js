import { useCallback, useEffect, useState } from 'react';
import { getCurrentUser } from '../services/api';
import { hasAnyPermission, hasPermission, hasRequiredPermissions } from '../services/permissions';

export default function useAuthUser() {
  const [user, setUser] = useState(getCurrentUser);

  useEffect(() => {
    const handleAuthChange = (event) => {
      setUser(event.detail?.user ?? getCurrentUser());
    };
    window.addEventListener('auth-changed', handleAuthChange);
    return () => window.removeEventListener('auth-changed', handleAuthChange);
  }, []);

  const can = useCallback((code) => hasPermission(user, code), [user]);
  const canAll = useCallback((codes) => hasRequiredPermissions(user, codes), [user]);
  const canAny = useCallback((codes) => hasAnyPermission(user, codes), [user]);

  return {
    user,
    permissions: user?.permissions ?? [],
    can,
    canAll,
    canAny,
  };
}
