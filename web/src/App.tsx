import { lazy, Suspense, useEffect } from 'react';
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
import StepUpGate from './components/account/StepUpGate';

/** 登录后才能到达的页面全部懒加载，未登录用户不下发管理页代码。 */
const DashboardPage = lazy(() => import('./pages/admin/DashboardPage'));
const UsersPage = lazy(() => import('./pages/admin/UsersPage'));
const UserDetailPage = lazy(() => import('./pages/admin/UserDetailPage'));
const GroupsPage = lazy(() => import('./pages/admin/GroupsPage'));
const SettingsPage = lazy(() => import('./pages/admin/SettingsPage'));
const SigningKeysPage = lazy(() => import('./pages/admin/SigningKeysPage'));
const RolesPage = lazy(() => import('./pages/admin/RolesPage'));
const ClientsPage = lazy(() => import('./pages/admin/clients/ClientsPage'));
const ClientDetailPage = lazy(() => import('./pages/admin/clients/ClientDetailPage'));
const ResourcesPage = lazy(() => import('./pages/admin/resources/ResourcesPage'));
const ResourceDetailPage = lazy(() => import('./pages/admin/resources/ResourceDetailPage'));
const GatewayApplicationsPage = lazy(() => import('./pages/admin/gateway/ApplicationsPage'));
const GatewayApplicationDetailPage = lazy(
  () => import('./pages/admin/gateway/ApplicationDetailPage'),
);
const GatewayClustersPage = lazy(() => import('./pages/admin/gateway/ClustersPage'));
const GatewayClusterDetailPage = lazy(() => import('./pages/admin/gateway/ClusterDetailPage'));
const GatewayPublishPage = lazy(() => import('./pages/admin/gateway/PublishPage'));
const SecurityPage = lazy(() => import('./pages/account/SecurityPage'));
const ProfilePage = lazy(() => import('./pages/account/ProfilePage'));
const AuthorizationsPage = lazy(() => import('./pages/account/AuthorizationsPage'));
const EmailChangeVerifyPage = lazy(() => import('./pages/account/EmailChangeVerifyPage'));

const pageLoading = (
  <div className="centered-page">
    <Spin size="large" />
  </div>
);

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
              <Suspense fallback={pageLoading}>
                <DashboardPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="users"
          element={
            <PermissionGate permission="users.read">
              <Suspense fallback={pageLoading}>
                <UsersPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="users/:id"
          element={
            <PermissionGate permission="users.read">
              <Suspense fallback={pageLoading}>
                <UserDetailPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="groups"
          element={
            <PermissionGate permission="groups.read">
              <Suspense fallback={pageLoading}>
                <GroupsPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="clients"
          element={
            <PermissionGate permission="clients.read">
              <Suspense fallback={pageLoading}>
                <ClientsPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="clients/:id"
          element={
            <PermissionGate permission="clients.read">
              <Suspense fallback={pageLoading}>
                <ClientDetailPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="resources"
          element={
            <PermissionGate permission="resources.read">
              <Suspense fallback={pageLoading}>
                <ResourcesPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="resources/:id"
          element={
            <PermissionGate permission="resources.read">
              <Suspense fallback={pageLoading}>
                <ResourceDetailPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="gateway/applications"
          element={
            <PermissionGate permission="gateway.read">
              <Suspense fallback={pageLoading}>
                <GatewayApplicationsPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="gateway/applications/:id"
          element={
            <PermissionGate permission="gateway.read">
              <Suspense fallback={pageLoading}>
                <GatewayApplicationDetailPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="gateway/clusters"
          element={
            <PermissionGate permission="gateway.read">
              <Suspense fallback={pageLoading}>
                <GatewayClustersPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="gateway/clusters/:id"
          element={
            <PermissionGate permission="gateway.read">
              <Suspense fallback={pageLoading}>
                <GatewayClusterDetailPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="gateway/publish"
          element={
            <PermissionGate permission="gateway.read">
              <Suspense fallback={pageLoading}>
                <GatewayPublishPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="roles"
          element={
            <PermissionGate permission="roles.read">
              <Suspense fallback={pageLoading}>
                <RolesPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="signing-keys"
          element={
            <PermissionGate permission="signing_keys.read">
              <Suspense fallback={pageLoading}>
                <SigningKeysPage />
              </Suspense>
            </PermissionGate>
          }
        />
        <Route
          path="settings"
          element={
            <PermissionGate permission="platform.settings.read">
              <Suspense fallback={pageLoading}>
                <SettingsPage />
              </Suspense>
            </PermissionGate>
          }
        />
      </Route>

      <Route
        path="/account"
        element={session.data ? <PortalShell /> : <Navigate to="/login" replace />}
      >
        <Route index element={<Navigate to="security" replace />} />
        <Route
          path="security"
          element={
            <Suspense fallback={pageLoading}>
              <SecurityPage />
            </Suspense>
          }
        />
        <Route
          path="profile"
          element={
            <Suspense fallback={pageLoading}>
              <ProfilePage />
            </Suspense>
          }
        />
        <Route
          path="authorizations"
          element={
            <Suspense fallback={pageLoading}>
              <AuthorizationsPage />
            </Suspense>
          }
        />
      </Route>

      <Route
        path="/account/email/verify/:token"
        element={
          <Suspense fallback={pageLoading}>
            <EmailChangeVerifyPage />
          </Suspense>
        }
      />

        <Route path="*" element={<Navigate to={fallback} replace />} />
      </Routes>

      <StepUpGate />
    </>
  );
}
