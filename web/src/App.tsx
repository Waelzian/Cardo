import { useEffect } from 'react';
import { Navigate, Route, Routes, useLocation, useNavigate } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import { Button, Spin } from 'antd';
import { ExclamationCircleOutlined } from '@ant-design/icons';
import { useSession, useSetupStatus } from './hooks';
import { setUnauthorizedHandler } from './api/http';
import { hasAdminAccess, userHome } from './lib/permissions';
import { subscribeSessionChange } from './lib/sessionChannel';
import PermissionGate from './components/PermissionGate';
import SetupPage from './pages/setup/SetupPage';
import LoginPage from './pages/auth/LoginPage';
import SelectAccountPage from './pages/auth/SelectAccountPage';
import ConsentPage from './pages/consent/ConsentPage';
import DevicePage from './pages/device/DevicePage';
import InvitePage from './pages/auth/InvitePage';
import RegisterPage from './pages/auth/RegisterPage';
import VerifyEmailPage from './pages/auth/VerifyEmailPage';
import AdminShell from './components/layout/AdminShell';
import PortalShell from './components/layout/PortalShell';
import DashboardPage from './pages/admin/DashboardPage';
import UsersPage from './pages/admin/UsersPage';
import UserDetailPage from './pages/admin/UserDetailPage';
import GroupsPage from './pages/admin/GroupsPage';
import SettingsPage from './pages/admin/SettingsPage';
import SigningKeysPage from './pages/admin/SigningKeysPage';
import RolesPage from './pages/admin/RolesPage';
import ClientsPage from './pages/admin/clients/ClientsPage';
import ClientDetailPage from './pages/admin/clients/ClientDetailPage';
import ResourcesPage from './pages/admin/resources/ResourcesPage';
import ResourceDetailPage from './pages/admin/resources/ResourceDetailPage';
import SecurityPage from './pages/account/SecurityPage';
import ProfilePage from './pages/account/ProfilePage';
import AuthorizationsPage from './pages/account/AuthorizationsPage';
import EmailChangeVerifyPage from './pages/account/EmailChangeVerifyPage';
import StepUpGate from './components/account/StepUpGate';

/** 这些页面自己消化 401；其余页面的 401 统一回登录页。 */
const AUTH_PREFIXES = [
  '/login',
  '/select-account',
  '/register',
  '/invite/',
  '/verify-email/',
  '/account/email/verify/',
  '/setup',
  '/device',
  '/consent',
];

export default function App() {
  const location = useLocation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const setup = useSetupStatus();
  const session = useSession();

  useEffect(() => {
    setUnauthorizedHandler((path) => {
      if (path === '/api/auth/me') {
        return;
      }

      if (AUTH_PREFIXES.some((prefix) => location.pathname.startsWith(prefix))) {
        return;
      }

      queryClient.clear();
      const from = `${location.pathname}${location.search}`;
      navigate(`/login?returnUrl=${encodeURIComponent(from)}&reauth=1`, { replace: true });
    });
    return () => setUnauthorizedHandler(null);
  }, [location.pathname, location.search, navigate, queryClient]);

  useEffect(
    () =>
      subscribeSessionChange(() => {
        queryClient.clear();
        window.location.reload();
      }),
    [queryClient],
  );

  useEffect(() => {
    if (!setup.data) {
      return;
    }

    if (!setup.data.initialized && location.pathname !== '/setup') {
      navigate('/setup', { replace: true });
      return;
    }

    if (setup.data.initialized && location.pathname === '/setup') {
      navigate(session.data ? userHome(session.data) : '/login', { replace: true });
    }
  }, [setup.data, session.data, location.pathname, navigate]);

  if (setup.isLoading || session.isLoading) {
    return (
      <div className="centered-page">
        <Spin size="large" />
      </div>
    );
  }

  if (session.isError) {
    return (
      <div className="centered-page">
        <div className="state error">
          <span className="state-icon" aria-hidden="true">
            <ExclamationCircleOutlined />
          </span>
          <h2>没能读取登录状态。</h2>
          <Button onClick={() => session.refetch()}>重试</Button>
        </div>
      </div>
    );
  }

  const fallback = setup.data?.initialized
    ? session.data
      ? userHome(session.data)
      : '/login'
    : '/setup';

  return (
    <>
      <Routes>
        <Route path="/setup" element={<SetupPage />} />
      <Route path="/login" element={<LoginPage />} />
      <Route path="/select-account" element={<SelectAccountPage />} />
      <Route path="/consent" element={<ConsentPage />} />
      <Route path="/device" element={<DevicePage />} />
      <Route path="/register" element={<RegisterPage />} />
      <Route path="/invite/:token" element={<InvitePage />} />
      <Route path="/verify-email/:token" element={<VerifyEmailPage />} />
      <Route path="/account/email/verify/:token" element={<EmailChangeVerifyPage />} />

      <Route
        path="/admin"
        element={
          hasAdminAccess(session.data) ? (
            <AdminShell />
          ) : (
            <Navigate to={session.data ? '/account/security' : '/login'} replace />
          )
        }
      >
        <Route
          index
          element={
            <PermissionGate permission="platform.read">
              <DashboardPage />
            </PermissionGate>
          }
        />
        <Route
          path="users"
          element={
            <PermissionGate permission="users.read">
              <UsersPage />
            </PermissionGate>
          }
        />
        <Route
          path="users/:id"
          element={
            <PermissionGate permission="users.read">
              <UserDetailPage />
            </PermissionGate>
          }
        />
        <Route
          path="groups"
          element={
            <PermissionGate permission="groups.read">
              <GroupsPage />
            </PermissionGate>
          }
        />
        <Route
          path="clients"
          element={
            <PermissionGate permission="clients.read">
              <ClientsPage />
            </PermissionGate>
          }
        />
        <Route
          path="clients/:id"
          element={
            <PermissionGate permission="clients.read">
              <ClientDetailPage />
            </PermissionGate>
          }
        />
        <Route
          path="resources"
          element={
            <PermissionGate permission="resources.read">
              <ResourcesPage />
            </PermissionGate>
          }
        />
        <Route
          path="resources/:id"
          element={
            <PermissionGate permission="resources.read">
              <ResourceDetailPage />
            </PermissionGate>
          }
        />
        <Route
          path="roles"
          element={
            <PermissionGate permission="roles.read">
              <RolesPage />
            </PermissionGate>
          }
        />
        <Route
          path="signing-keys"
          element={
            <PermissionGate permission="signing_keys.read">
              <SigningKeysPage />
            </PermissionGate>
          }
        />
        <Route
          path="settings"
          element={
            <PermissionGate permission="platform.settings.read">
              <SettingsPage />
            </PermissionGate>
          }
        />
      </Route>

      <Route
        path="/account"
        element={session.data ? <PortalShell /> : <Navigate to="/login" replace />}
      >
        <Route index element={<Navigate to="security" replace />} />
        <Route path="security" element={<SecurityPage />} />
        <Route path="profile" element={<ProfilePage />} />
        <Route path="authorizations" element={<AuthorizationsPage />} />
      </Route>

        <Route path="*" element={<Navigate to={fallback} replace />} />
      </Routes>

      <StepUpGate />
    </>
  );
}
