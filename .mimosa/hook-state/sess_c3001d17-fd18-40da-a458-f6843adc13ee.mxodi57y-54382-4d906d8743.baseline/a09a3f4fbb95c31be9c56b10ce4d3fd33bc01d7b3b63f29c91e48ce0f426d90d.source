import { useEffect } from "react";
import { Navigate, Outlet, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import { setUnauthorizedHandler } from "@/panel/api";
import { AppShell } from "@/panel/components/shell/AppShell";
import { SetupGate } from "@/panel/components/SetupGate";
import { useSession } from "@/panel/hooks/panelSession";
import { IdentityUnavailablePage } from "@/panel/pages/auth/IdentityUnavailablePage";
import { NoPanelAccessPage } from "@/panel/pages/auth/NoPanelAccessPage";
import { PanelLoginPage } from "@/panel/pages/auth/PanelLoginPage";
import { AppDeployWizardPage } from "@/panel/pages/apps/AppDeployWizardPage";
import { AppDeploymentDetailPage } from "@/panel/pages/apps/AppDeploymentDetailPage";
import { AppDeploymentsPage } from "@/panel/pages/apps/AppDeploymentsPage";
import { AppPackageDetailPage } from "@/panel/pages/apps/AppPackageDetailPage";
import { AppStorePage } from "@/panel/pages/apps/AppStorePage";
import { CertificatesPage } from "@/panel/pages/certificates/CertificatesPage";
import { SecurityAuditPage } from "@/panel/pages/audit/SecurityAuditPage";
import { ApplicationsPage } from "@/panel/pages/gateway/applications/ApplicationsPage";
import { CertificateBindingsPage } from "@/panel/pages/gateway/certificate-bindings/CertificateBindingsPage";
import { ConsumersPage } from "@/panel/pages/gateway/consumers/ConsumersPage";
import { DriftPage } from "@/panel/pages/gateway/drift/DriftPage";
import { GlobalPluginsPage } from "@/panel/pages/gateway/global-plugins/GlobalPluginsPage";
import { RegistryPage } from "@/panel/pages/gateway/registry/RegistryPage";
import { ObservabilityPage } from "@/panel/pages/gateway/observability/ObservabilityPage";
import { NativeResourcesPage } from "@/panel/pages/gateway/native-resources/NativeResourcesPage";
import { PluginPacksPage } from "@/panel/pages/gateway/plugin-packs/PluginPacksPage";
import { ReleasesPage } from "@/panel/pages/gateway/releases/ReleasesPage";
import { RoutesPage } from "@/panel/pages/gateway/routes/RoutesPage";
import { UpstreamsPage } from "@/panel/pages/gateway/upstreams/UpstreamsPage";
import { ClientsPage } from "@/panel/pages/identity/clients/ClientsPage";
import { GroupsPage } from "@/panel/pages/identity/groups/GroupsPage";
import { SigningKeysPage } from "@/panel/pages/identity/keys/SigningKeysPage";
import { ResourcesPage } from "@/panel/pages/identity/resources/ResourcesPage";
import { RolesPage } from "@/panel/pages/identity/roles/RolesPage";
import { ScopesPage } from "@/panel/pages/identity/scopes/ScopesPage";
import { SettingsPage } from "@/panel/pages/identity/settings/SettingsPage";
import { UsersPage } from "@/panel/pages/identity/users/UsersPage";
import { AgentUpdateJobPage } from "@/panel/pages/servers/AgentUpdateJobPage";
import { AgentUpdatesPage } from "@/panel/pages/servers/AgentUpdatesPage";
import { AlertRulesPage } from "@/panel/pages/servers/AlertRulesPage";
import { ServerDetailPage } from "@/panel/pages/servers/ServerDetailPage";
import { ServerTaskDetailPage } from "@/panel/pages/servers/ServerTaskDetailPage";
import { ServerTasksPage } from "@/panel/pages/servers/ServerTasksPage";
import { ServersPage } from "@/panel/pages/servers/ServersPage";
import { OverviewPage } from "@/panel/pages/overview/OverviewPage";
import { RealtimeMapPage } from "@/panel/pages/realtime/RealtimeMapPage";
import { PlatformSettingsPage } from "@/panel/pages/settings/PlatformSettingsPage";
import { SetupPage } from "@/panel/pages/setup/SetupPage";
import { ForbiddenPage, NotFoundPage } from "@/panel/pages/NotFoundPage";
import { BootScreen } from "@/shared/components/BootScreen";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission, homePathFor } from "@/shared/lib/permissions";

function SessionExpiryBridge() {
  const { setUser } = useSession();
  const navigate = useNavigate();
  const location = useLocation();

  useEffect(() => {
    setUnauthorizedHandler((path) => {
      if (
        path === "/api/panel/session"
        || path.startsWith("/api/public/")
        || path.startsWith("/api/setup/")
      ) {
        return;
      }

      setUser(null);

      if (location.pathname.startsWith("/login") || location.pathname.startsWith("/setup")) {
        return;
      }

      const returnUrl = `${location.pathname}${location.search}`;
      navigate(`/login?returnUrl=${encodeURIComponent(returnUrl)}&expired=1`, { replace: true });
    });

    return () => setUnauthorizedHandler(null);
  }, [location.pathname, location.search, navigate, setUser]);

  return null;
}

function RequirePanelAuth() {
  const { user, loading, unavailable, refresh } = useSession();
  const location = useLocation();
  const { t } = useI18n();

  if (loading) {
    return <BootScreen message={t("common.loading")} />;
  }

  if (unavailable && !user) {
    return <IdentityUnavailablePage onRetry={() => { void refresh(); }} />;
  }

  if (!user) {
    const returnUrl = `${location.pathname}${location.search}`;
    return <Navigate to={`/login?returnUrl=${encodeURIComponent(returnUrl)}`} replace />;
  }

  return <Outlet />;
}

function PanelIndex() {
  const { user } = useSession();
  return <Navigate to={homePathFor(user)} replace />;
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
    "apps.read",
    "certificates.read",
    "audit.read",
  ].some((permission) => hasPermission(user, permission));

  return allowed ? <AppShell /> : <NoPanelAccessPage />;
}

function Guard({ permission, children }: { permission: string; children: React.ReactNode }) {
  const { user } = useSession();
  return hasPermission(user, permission) ? children : <ForbiddenPage />;
}

/** Route guard that accepts any one of several permissions. */
function GuardAny({ permissions, children }: { permissions: string[]; children: React.ReactNode }) {
  const { user } = useSession();
  return permissions.some((permission) => hasPermission(user, permission)) ? children : <ForbiddenPage />;
}

function LegacyRedirect({ from, to, keepQuery = true }: { from: string; to: string; keepQuery?: boolean }) {
  const { pathname, search } = useLocation();
  const suffix = pathname.slice(from.length);
  return <Navigate to={`${to}${suffix}${keepQuery ? search : ""}`} replace />;
}

export default function App() {
  return (
    <SetupGate>
      <SessionExpiryBridge />
      <Routes>
        <Route path="/setup" element={<SetupPage />} />
        <Route path="/login" element={<PanelLoginPage />} />

        <Route element={<RequirePanelAuth />}>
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
              path="/audit/realtime"
              element={
                <Guard permission="gateway.read">
                  <RealtimeMapPage />
                </Guard>
              }
            />
            <Route
              path="/nodes"
              element={
                <Guard permission="servers.read">
                  <ServersPage />
                </Guard>
              }
            />
            <Route
              path="/nodes/agent-updates"
              element={
                <Guard permission="servers.read">
                  <AgentUpdatesPage />
                </Guard>
              }
            />
            <Route
              path="/nodes/agent-updates/:jobId"
              element={
                <Guard permission="servers.read">
                  <AgentUpdateJobPage />
                </Guard>
              }
            />
            <Route
              path="/nodes/alerts"
              element={
                <Guard permission="servers.read">
                  <AlertRulesPage />
                </Guard>
              }
            />
            <Route
              path="/nodes/tasks"
              element={
                <Guard permission="servers.read">
                  <ServerTasksPage />
                </Guard>
              }
            />
            <Route
              path="/nodes/tasks/:taskId"
              element={
                <Guard permission="servers.read">
                  <ServerTaskDetailPage />
                </Guard>
              }
            />
            <Route
              path="/nodes/deployments"
              element={
                <Guard permission="apps.read">
                  <AppDeploymentsPage />
                </Guard>
              }
            />
            <Route
              path="/nodes/deployments/:id"
              element={
                <Guard permission="apps.read">
                  <AppDeploymentDetailPage />
                </Guard>
              }
            />
            <Route
              path="/nodes/:serverId"
              element={
                <Guard permission="servers.read">
                  <ServerDetailPage />
                </Guard>
              }
            />
            <Route
              path="/apps"
              element={
                <Guard permission="apps.read">
                  <AppStorePage />
                </Guard>
              }
            />
            <Route
              path="/apps/packages/:id"
              element={
                <Guard permission="apps.read">
                  <AppPackageDetailPage />
                </Guard>
              }
            />
            <Route
              path="/apps/packages/:id/deploy"
              element={
                <Guard permission="apps.deploy">
                  <AppDeployWizardPage />
                </Guard>
              }
            />
            <Route
              path="/gateway/registry"
              element={
                <Guard permission="gateway.read">
                  <RegistryPage />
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
              path="/certificates"
              element={
                <Guard permission="certificates.read">
                  <CertificatesPage />
                </Guard>
              }
            />
            <Route
              path="/certificates/bindings"
              element={
                <GuardAny permissions={["certificates.read", "gateway.read"]}>
                  <CertificateBindingsPage />
                </GuardAny>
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
              path="/identity/users"
              element={
                <Guard permission="users.read">
                  <UsersPage />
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
              path="/audit"
              element={
                <Guard permission="audit.read">
                  <SecurityAuditPage />
                </Guard>
              }
            />
            <Route
              path="/audit/observability"
              element={
                <Guard permission="platform.read">
                  <ObservabilityPage />
                </Guard>
              }
            />
            <Route
              path="/settings"
              element={
                <Guard permission="platform.settings.read">
                  <PlatformSettingsPage />
                </Guard>
              }
            />

            <Route path="/servers/*" element={<LegacyRedirect from="/servers" to="/nodes" />} />
            <Route
              path="/apps/deployments/*"
              element={<LegacyRedirect from="/apps/deployments" to="/nodes/deployments" />}
            />
            <Route
              path="/deployments/*"
              element={<LegacyRedirect from="/deployments" to="/nodes/deployments" />}
            />
            <Route path="/realtime" element={<Navigate to="/audit/realtime" replace />} />
            <Route path="/security-audit" element={<Navigate to="/audit" replace />} />
            <Route
              path="/gateway/observability/*"
              element={<LegacyRedirect from="/gateway/observability" to="/audit/observability" />}
            />
            <Route
              path="/gateway/certificates/*"
              element={<LegacyRedirect from="/gateway/certificates" to="/certificates" />}
            />
            <Route
              path="/gateway/certificate-bindings/*"
              element={<LegacyRedirect from="/gateway/certificate-bindings" to="/certificates/bindings" />}
            />
            <Route
              path="/identity/certificate-issuers"
              element={<Navigate to="/certificates?tab=issuers" replace />}
            />
            <Route path="/platform/settings" element={<Navigate to="/settings" replace />} />
            <Route path="*" element={<NotFoundPage />} />
          </Route>
        </Route>
      </Routes>
    </SetupGate>
  );
}
