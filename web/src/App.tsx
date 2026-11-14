import { useEffect } from 'react';
import { Navigate, Route, Routes, useLocation, useNavigate } from 'react-router-dom';
import { Spin } from 'antd';
import { useSession, useSetupStatus } from './hooks';
import SetupPage from './pages/setup/SetupPage';
import LoginPage from './pages/auth/LoginPage';
import InvitePage from './pages/auth/InvitePage';
import RegisterPage from './pages/auth/RegisterPage';
import VerifyEmailPage from './pages/auth/VerifyEmailPage';
import AdminLayout from './pages/admin/AdminLayout';
import DashboardPage from './pages/admin/DashboardPage';
import UsersPage from './pages/admin/UsersPage';
import UserDetailPage from './pages/admin/UserDetailPage';
import GroupsPage from './pages/admin/GroupsPage';
import SettingsPage from './pages/admin/SettingsPage';
import AccountLayout from './pages/account/AccountLayout';
import SecurityPage from './pages/account/SecurityPage';

export default function App() {
  const location = useLocation();
  const navigate = useNavigate();
  const setup = useSetupStatus();
  const session = useSession();

  useEffect(() => {
    if (!setup.data) {
      return;
    }

    if (!setup.data.initialized && location.pathname !== '/setup') {
      navigate('/setup', { replace: true });
      return;
    }

    if (setup.data.initialized && location.pathname === '/setup') {
      navigate(session.data ? homeFor(session.data.isPlatformAdmin) : '/login', { replace: true });
    }
  }, [setup.data, session.data, location.pathname, navigate]);

  if (setup.isLoading || session.isLoading) {
    return (
      <div className="centered-page">
        <Spin size="large" />
      </div>
    );
  }

  const fallback = setup.data?.initialized
    ? session.data
      ? homeFor(session.data.isPlatformAdmin)
      : '/login'
    : '/setup';

  return (
    <Routes>
      <Route path="/setup" element={<SetupPage />} />
      <Route path="/login" element={<LoginPage />} />
      <Route path="/register" element={<RegisterPage />} />
      <Route path="/invite/:token" element={<InvitePage />} />
      <Route path="/verify-email/:token" element={<VerifyEmailPage />} />

      <Route
        path="/admin"
        element={
          session.data?.isPlatformAdmin ? (
            <AdminLayout />
          ) : (
            <Navigate to={session.data ? '/account/security' : '/login'} replace />
          )
        }
      >
        <Route index element={<DashboardPage />} />
        <Route path="users" element={<UsersPage />} />
        <Route path="users/:id" element={<UserDetailPage />} />
        <Route path="groups" element={<GroupsPage />} />
        <Route path="settings" element={<SettingsPage />} />
      </Route>

      <Route
        path="/account"
        element={session.data ? <AccountLayout /> : <Navigate to="/login" replace />}
      >
        <Route index element={<Navigate to="security" replace />} />
        <Route path="security" element={<SecurityPage />} />
      </Route>

      <Route path="*" element={<Navigate to={fallback} replace />} />
    </Routes>
  );
}

function homeFor(isPlatformAdmin: boolean) {
  return isPlatformAdmin ? '/admin' : '/account/security';
}
