import React, { useEffect, useState } from 'react';
import { BrowserRouter, Navigate, Route, Routes, useLocation, useNavigate } from 'react-router';
import { ShieldAlert } from 'lucide-react';
import AppLayout from './components/layout/AppLayout';
import Button from './components/ui/Button';
import Card from './components/ui/Card';
import LoginPage from './pages/LoginPage';
import useAuthUser from './hooks/useAuthUser';
import { publicRoutes, routes } from './routes';
import { isAuthenticated, refreshCurrentUser } from './services/api';
import { getDefaultPathForUser, hasRequiredPermissions } from './services/permissions';

function ProtectedRoute({ children }) {
  const location = useLocation();
  const { user } = useAuthUser();
  const [syncing, setSyncing] = useState(
    () => isAuthenticated() && !Array.isArray(user?.permissions),
  );

  useEffect(() => {
    if (!isAuthenticated() || Array.isArray(user?.permissions)) {
      setSyncing(false);
      return;
    }
    let active = true;
    setSyncing(true);
    refreshCurrentUser()
      .catch(() => {})
      .finally(() => { if (active) setSyncing(false); });
    return () => { active = false; };
  }, [user]);

  if (!isAuthenticated()) {
    return <Navigate to="/login" state={{ from: location.pathname }} replace />;
  }
  if (syncing) {
    return (
      <div className="min-h-screen bg-[#F8FAFC] flex items-center justify-center text-sm text-[#475569]">
        Đang tải thông tin phiên làm việc…
      </div>
    );
  }
  return children;
}

function PermissionRoute({ requiredPermissions, children }) {
  const { user } = useAuthUser();
  const navigate = useNavigate();

  if (!hasRequiredPermissions(user, requiredPermissions)) {
    const fallbackPath = getDefaultPathForUser(routes, user);
    return (
      <Card className="max-w-xl mx-auto mt-8">
        <div className="flex items-start gap-3">
          <div className="w-10 h-10 rounded bg-[#FFF1F2] border border-[#FECDD3] flex items-center justify-center text-[#BE123C] shrink-0">
            <ShieldAlert size={20} />
          </div>
          <div className="space-y-3">
            <div>
              <h2 className="text-lg font-heading font-semibold text-[#0F172A]">
                Bạn không có quyền truy cập chức năng này
              </h2>
              <p className="mt-1 text-sm text-[#475569]">
                Vai trò hiện tại ({user?.roleName || user?.roleCode || 'Chưa xác định'}) không được cấp quyền sử dụng trang này.
              </p>
            </div>
            <Button variant="secondary" onClick={() => navigate(fallbackPath, { replace: true })}>
              Quay về trang được phép
            </Button>
          </div>
        </div>
      </Card>
    );
  }
  return children;
}

function DefaultRedirect() {
  const { user } = useAuthUser();
  return <Navigate to={getDefaultPathForUser(routes, user)} replace />;
}

// Thêm trang mới: sửa src/routes.jsx, không sửa file này.
export default function App() {
  return (
    <BrowserRouter>
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        {publicRoutes.map((route) => (
          <Route key={route.path} path={route.path} element={route.element} />
        ))}
        <Route
          element={
            <ProtectedRoute>
              <AppLayout />
            </ProtectedRoute>
          }
        >
          {routes.map((route) => (
            <Route
              key={route.path}
              path={route.path}
              element={
                <PermissionRoute requiredPermissions={route.requiredPermissions}>
                  {route.element}
                </PermissionRoute>
              }
            />
          ))}
          <Route path="*" element={<DefaultRedirect />} />
        </Route>
      </Routes>
    </BrowserRouter>
  );
}
