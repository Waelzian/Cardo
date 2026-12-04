import { useEffect } from "react";
import { Navigate, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import { setUnauthorizedHandler } from "@/api";
import { AppShell } from "@/components/shell/AppShell";
import { RequireAuth } from "@/components/portal/Guards";
import { SetupGate } from "@/components/portal/SetupGate";
import { useSession } from "@/hooks/session";
import { hasPermission, homePathFor } from "@/lib/permissions";
import { OverviewPage } from "@/pages/overview/OverviewPage";
import { EnvironmentsPage } from "@/pages/gateway/environments/EnvironmentsPage";
import { ApplicationsPage } from "@/pages/gateway/applications/ApplicationsPage";
import { RoutesPage } from "@/pages/gateway/routes/RoutesPage";
import { UpstreamsPage } from "@/pages/gateway/upstreams/UpstreamsPage";
import { CertificatesPage } from "@/pages/gateway/certificates/CertificatesPage";
import { ConsumersPage } from "@/pages/gateway/consumers/ConsumersPage";
import { GlobalPluginsPage } from "@/pages/gateway/global-plugins/GlobalPluginsPage";
import { PluginPacksPage } from "@/pages/gateway/plugin-packs/PluginPacksPage";
import { NativeResourcesPage } from "@/pages/gateway/native-resources/NativeResourcesPage";
import { ReleasesPage } from "@/pages/gateway/releases/ReleasesPage";
import { DriftPage } from "@/pages/gateway/drift/DriftPage";
import { UsersPage } from "@/pages/identity/users/UsersPage";
import { GroupsPage } from "@/pages/identity/groups/GroupsPage";
import { RolesPage } from "@/pages/identity/roles/RolesPage";
import { ClientsPage } from "@/pages/identity/clients/ClientsPage";
import { ResourcesPage } from "@/pages/identity/resources/ResourcesPage";
import { ScopesPage } from "@/pages/identity/scopes/ScopesPage";
import { SigningKeysPage } from "@/pages/identity/keys/SigningKeysPage";
import { SettingsPage } from "@/pages/identity/settings/SettingsPage";
import { ServersPage } from "@/pages/servers/ServersPage";
import { ServerDetailPage } from "@/pages/servers/ServerDetailPage";
import { ServerTaskDetailPage } from "@/pages/servers/ServerTaskDetailPage";
import { ServerTasksPage } from "@/pages/servers/ServerTasksPage";
import { AlertRulesPage } from "@/pages/servers/AlertRulesPage";
import { AgentUpdatesPage } from "@/pages/servers/AgentUpdatesPage";
import { AgentUpdateJobPage } from "@/pages/servers/AgentUpdateJobPage";
import { CertificateIssuersPage } from "@/pages/identity/certificate-issuers/CertificateIssuersPage";
import { AccountLayout } from "@/pages/account/AccountLayout";
import { ProfilePage } from "@/pages/account/ProfilePage";
import { SecurityPage } from "@/pages/account/SecurityPage";
import { SessionsPage } from "@/pages/account/SessionsPage";
import { AuthorizationsPage } from "@/pages/account/AuthorizationsPage";
import { LoginPage } from "@/pages/portal/LoginPage";
import { SelectAccountPage } from "@/pages/portal/SelectAccountPage";
import { ConsentPage } from "@/pages/portal/ConsentPage";
import { DevicePage } from "@/pages/portal/DevicePage";
import { RegisterPage } from "@/pages/portal/RegisterPage";
import { InvitationPage } from "@/pages/portal/InvitationPage";
import { EmailChangeVerifyPage, VerifyEmailPage } from "@/pages/portal/VerifyEmailPage";
import { SetupPage } from "@/pages/setup/SetupPage";
import { ForbiddenPage, NotFoundPage, PublicNotFoundPage } from "@/pages/NotFoundPage";

function SessionExpiryBridge() {
  const { setUser } = useSession();
  const navigate = useNavigate();
  const location = useLocation();

  useEffect(() => {
    setUnauthorizedHandler((path) => {
      if (
        path === "/api/auth/login"
        || path.startsWith("/api/auth/mfa")
        || path.startsWith("/api/auth/passkey")
        || path.startsWith("/api/auth/invitations")
        || path.startsWith("/api/auth/register")
        || path.startsWith("/api/auth/verify-email")
        || path.startsWith("/api/auth/registration")
      ) {
        return;
      }

      setUser(null);

      if (location.pathname.startsWith("/login") || location.pathname.startsWith("/setup")) {
        return;
      }

      const returnUrl = `${location.pathname}${location.search}`;
      navigate(`/login?returnUrl=${encodeURIComponent(returnUrl)}`, { replace: true });
    });

    return () => setUnauthorizedHandler(null);
  }, [location.pathname, location.search, navigate, setUser]);

  return null;
}

function PanelIndex() {
  const { user } = useSession();
  const target = homePathFor(user);
  return <Navigate to={target.startsWith("/account") ? target : "/overview"} replace />;
}

function PanelGate() {
  const { user } = useSession();
  const allowed = [
    "platform.read",
    "users.read",
    "groups.read",
    "roles.read",
    "clients.read",
    "resources.read",
    "signing_keys.read",
    "platform.settings.read",
    "gateway.read",
    "servers.read",
  ].some((permission) => hasPermission(user, permission));

  return allowed ? <AppShell /> : <Navigate to="/account/profile" replace />;
}

function Guard({ permission, children }: { permission: string; children: React.ReactNode }) {
  const { user } = useSession();
  return hasPermission(user, permission) ? children : <ForbiddenPage />;
}

export default function App() {
  return (
    <SetupGate>
      <SessionExpiryBridge />
      <Routes>
        <Route path="/setup" element={<SetupPage />} />
        <Route path="/login" element={<LoginPage />} />
        <Route path="/register" element={<RegisterPage />} />
        <Route path="/verify-email" element={<VerifyEmailPage />} />
        <Route path="/verify-email/:token" element={<VerifyEmailPage />} />
        <Route path="/invite/:token" element={<InvitationPage />} />
        <Route path="/account/email/verify/:token" element={<EmailChangeVerifyPage />} />

        <Route element={<RequireAuth />}>
          <Route path="/select-account" element={<SelectAccountPage />} />
          <Route path="/consent" element={<ConsentPage />} />
          <Route path="/device" element={<DevicePage />} />

          <Route path="/account" element={<AccountLayout />}>
            <Route index element={<Navigate to="profile" replace />} />
            <Route path="profile" element={<ProfilePage />} />
            <Route path="security" element={<SecurityPage />} />
            <Route path="sessions" element={<SessionsPage />} />
            <Route path="authorizations" element={<AuthorizationsPage />} />
          </Route>

          <Route element={<PanelGate />}>
            <Route path="/" element={<PanelIndex />} />
            <Route
              path="/overview"
              element={
                <Guard permission="platform.read">
                  <OverviewPage />
                </Guard>
              }
            />
            <Route
              path="/servers"
              element={
                <Guard permission="servers.read">
                  <ServersPage />
                </Guard>
              }
            />
            <Route
              path="/servers/agent-updates"
              element={
                <Guard permission="servers.read">
                  <AgentUpdatesPage />
                </Guard>
              }
            />
            <Route
              path="/servers/agent-updates/:jobId"
              element={
                <Guard permission="servers.read">
                  <AgentUpdateJobPage />
                </Guard>
              }
            />
            <Route
              path="/servers/alerts"
              element={
                <Guard permission="servers.read">
                  <AlertRulesPage />
                </Guard>
              }
            />
            <Route
              path="/servers/tasks"
              element={
                <Guard permission="servers.read">
                  <ServerTasksPage />
                </Guard>
              }
            />
            <Route
              path="/servers/tasks/:taskId"
              element={
                <Guard permission="servers.read">
                  <ServerTaskDetailPage />
                </Guard>
              }
            />
            <Route
              path="/servers/:serverId"
              element={
                <Guard permission="servers.read">
                  <ServerDetailPage />
                </Guard>
              }
            />
            <Route
              path="/identity/users"
              element={
                <Guard permission="users.read">
                  <UsersPage />
                </Guard>
              }
            />

            <Route
              path="/gateway/environments"
              element={
                <Guard permission="gateway.read">
                  <EnvironmentsPage />
                </Guard>
              }
            />
            <Route
              path="/gateway/applications"
              element={
                <Guard permission="gateway.read">
                  <ApplicationsPage />
                </Guard>
              }
            />
            <Route
              path="/gateway/routes"
              element={
                <Guard permission="gateway.read">
                  <RoutesPage />
                </Guard>
              }
            />
            <Route
              path="/gateway/upstreams"
              element={
                <Guard permission="gateway.read">
                  <UpstreamsPage />
                </Guard>
              }
            />
            <Route
              path="/gateway/certificates"
              element={
                <Guard permission="gateway.read">
                  <CertificatesPage />
                </Guard>
              }
            />
            <Route
              path="/gateway/consumers"
              element={
                <Guard permission="gateway.read">
                  <ConsumersPage />
                </Guard>
              }
            />
            <Route
              path="/gateway/global-plugins"
              element={
                <Guard permission="gateway.read">
                  <GlobalPluginsPage />
                </Guard>
              }
            />
            <Route
              path="/gateway/plugin-packs"
              element={
                <Guard permission="gateway.read">
                  <PluginPacksPage />
                </Guard>
              }
            />
            <Route
              path="/gateway/native-resources"
              element={
                <Guard permission="gateway.read">
                  <NativeResourcesPage />
                </Guard>
              }
            />
            <Route
              path="/gateway/releases"
              element={
                <Guard permission="gateway.read">
                  <ReleasesPage />
                </Guard>
              }
            />
            <Route
              path="/gateway/drift"
              element={
                <Guard permission="gateway.read">
                  <DriftPage />
                </Guard>
              }
            />
            <Route
              path="/identity/groups"
              element={
                <Guard permission="groups.read">
                  <GroupsPage />
                </Guard>
              }
            />
            <Route
              path="/identity/roles"
              element={
                <Guard permission="roles.read">
                  <RolesPage />
                </Guard>
              }
            />
            <Route
              path="/identity/clients"
              element={
                <Guard permission="clients.read">
                  <ClientsPage />
                </Guard>
              }
            />
            <Route
              path="/identity/resources"
              element={
                <Guard permission="resources.read">
                  <ResourcesPage />
                </Guard>
              }
            />
            <Route
              path="/identity/scopes"
              element={
                <Guard permission="resources.read">
                  <ScopesPage />
                </Guard>
              }
            />
            <Route
              path="/identity/signing-keys"
              element={
                <Guard permission="signing_keys.read">
                  <SigningKeysPage />
                </Guard>
              }
            />
            <Route
              path="/identity/settings"
              element={
                <Guard permission="platform.settings.read">
                  <SettingsPage />
                </Guard>
              }
            />
            <Route
              path="/identity/certificate-issuers"
              element={
                <Guard permission="platform.settings.read">
                  <CertificateIssuersPage />
                </Guard>
              }
            />
            <Route path="*" element={<NotFoundPage />} />
          </Route>
        </Route>

        <Route path="*" element={<PublicNotFoundPage />} />
      </Routes>
    </SetupGate>
  );
}
