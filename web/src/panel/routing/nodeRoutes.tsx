import { Route } from "react-router-dom";
import { OverviewPage } from "@/panel/pages/overview/OverviewPage";
import { AgentUpdateJobPage } from "@/panel/pages/servers/AgentUpdateJobPage";
import { AgentUpdatesPage } from "@/panel/pages/servers/AgentUpdatesPage";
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
      path="/nodes/:serverId"
      element={
        <Guard permission="servers.read">
          <ServerDetailPage />
        </Guard>
      }
    />
  </>
);
