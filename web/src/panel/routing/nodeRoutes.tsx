import { Route } from "react-router-dom";
import { AppDeployWizardPage } from "@/panel/pages/apps/AppDeployWizardPage";
import { AppDeploymentDetailPage } from "@/panel/pages/apps/AppDeploymentDetailPage";
import { AppDeploymentsPage } from "@/panel/pages/apps/AppDeploymentsPage";
import { AppPackageDetailPage } from "@/panel/pages/apps/AppPackageDetailPage";
import { AppStorePage } from "@/panel/pages/apps/AppStorePage";
import { OverviewPage } from "@/panel/pages/overview/OverviewPage";
import { LiveObservePage } from "@/panel/pages/realtime/LiveObservePage";
import { RealtimeMapPage } from "@/panel/pages/realtime/RealtimeMapPage";
import { AgentUpdateJobPage } from "@/panel/pages/servers/AgentUpdateJobPage";
import { AgentUpdatesPage } from "@/panel/pages/servers/AgentUpdatesPage";
import { AlertRulesPage } from "@/panel/pages/servers/AlertRulesPage";
import { ServerDetailPage } from "@/panel/pages/servers/ServerDetailPage";
import { ServerTaskDetailPage } from "@/panel/pages/servers/ServerTaskDetailPage";
import { ServerTasksPage } from "@/panel/pages/servers/ServerTasksPage";
import { ServersPage } from "@/panel/pages/servers/ServersPage";
import { Guard } from "./RouteGuards";

export const nodeRoutes = (
  <>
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
      path="/audit/live"
      element={
        <Guard permission="platform.read">
          <LiveObservePage />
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
  </>
);
