import React, { useCallback, useEffect, useState } from 'react';
import {
  Navigate,
  Route,
  RouterProvider,
  createBrowserRouter,
  createRoutesFromElements,
  useLocation,
  useNavigate,
} from 'react-router';
import { RefreshCw, ShieldAlert } from 'lucide-react';
import AppLayout from './components/layout/AppLayout';
import UnsavedChangesGuard from './components/layout/UnsavedChangesGuard';
import Button from './components/ui/Button';
import Card from './components/ui/Card';
import { ConfirmHost } from './components/ui/ConfirmDialog';
import ToastHost from './components/ui/ToastHost';
import LoginPage from './pages/LoginPage';
import useAuthUser from './hooks/useAuthUser';
import { publicRoutes, routes } from './routes';
import { isAuthenticated, refreshCurrentUser } from './services/api';
import { canAccessRoute, getDefaultPathForUser } from './services/permissions';

function ProtectedRoute({ children }) {
  const location = useLocation();
  const { user } = useAuthUser();
  const [syncing, setSyncing] = useState(
    () => isAuthenticated() && !Array.isArray(user?.permissions),
  );
  const [syncError, setSyncError] = useState(null);

  const syncSession = useCallback(async () => {
    setSyncing(true);
    setSyncError(null);
    try {
      await refreshCurrentUser();
    } catch (err) {
      setSyncError(err?.message || 'Không thể tải thông tin phân quyền phiên làm việc.');
    } finally {
      setSyncing(false);
    }
  }, []);

  useEffect(() => {
    if (!isAuthenticated() || Array.isArray(user?.permissions)) {
      setSyncing(false);
      setSyncError(null);
      return;
    }
    let active = true;
    setSyncing(true);
    setSyncError(null);
    refreshCurrentUser()
      .catch((err) => {
        if (active) setSyncError(err?.message || 'Không thể tải thông tin phân quyền phiên làm việc.');
      })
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
  if (syncError && !Array.isArray(user?.permissions)) {
    return (
      <div className="min-h-screen bg-[#F8FAFC] flex items-center justify-center p-4">
        <Card className="max-w-md w-full">
          <div className="space-y-4">
            <div className="flex items-start gap-3">
              <div className="w-10 h-10 rounded bg-[#FFF1F2] border border-[#FECDD3] flex items-center justify-center text-[#BE123C] shrink-0">
                <ShieldAlert size={20} />
              </div>
              <div>
                <h2 className="text-base font-heading font-semibold text-[#0F172A]">
                  Không thể tải quyền của phiên làm việc
                </h2>
                <p className="mt-1 text-sm text-[#475569]">{syncError}</p>
              </div>
            </div>
            <div className="flex justify-end">
              <Button variant="secondary" icon={RefreshCw} onClick={syncSession}>
                Thử lại
              </Button>
            </div>
          </div>
        </Card>
      </div>
    );
  }
  // UC-24 A1: đang dùng mật khẩu tạm thì chỉ được vào trang đổi mật khẩu.
  if (user?.mustChangePassword && location.pathname !== '/doi-mat-khau') {
    return <Navigate to="/doi-mat-khau" replace />;
  }
  return children;
}

function PermissionRoute({ route, children }) {
  const { user } = useAuthUser();
  const navigate = useNavigate();

  if (!canAccessRoute(user, route)) {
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

// Data router để UnsavedChangesGuard dùng được useBlocker. Thêm trang mới: sửa src/routes.jsx, không sửa file này.
const router = createBrowserRouter(createRoutesFromElements(
  <Route element={<><UnsavedChangesGuard /><ConfirmHost /><ToastHost /></>}>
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
            <PermissionRoute route={route}>
              {route.element}
            </PermissionRoute>
          }
        />
      ))}
      <Route path="*" element={<DefaultRedirect />} />
    </Route>
  </Route>
));

export default function App() {
  return <RouterProvider router={router} />;
}
