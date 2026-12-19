import { Navigate, Route } from "react-router-dom";
import { ObservabilityPage } from "@/panel/pages/gateway/observability/ObservabilityPage";
import { ObserveSectionPage } from "@/panel/pages/realtime/LiveObservePage";
import { RealtimeMapPage } from "@/panel/pages/realtime/RealtimeMapPage";
import { AlertRulesPage } from "@/panel/pages/servers/AlertRulesPage";
import { Guard } from "./RouteGuards";

export const observeRoutes = (
  <>
    <Route path="/observe" element={<Navigate to="/observe/gateways" replace />} />
    <Route
      path="/observe/gateways"
      element={
        <Guard permission="platform.read">
          <ObservabilityPage />
        </Guard>
      }
    />
    <Route
      path="/observe/network"
      element={
        <Guard permission="platform.read">
          <ObserveSectionPage section="traffic" />
        </Guard>
      }
    />
    <Route
      path="/observe/realtime"
      element={
        <Guard permission="gateway.read">
          <RealtimeMapPage />
        </Guard>
      }
    />
    <Route
      path="/observe/logs"
      element={
        <Guard permission="platform.read">
          <ObserveSectionPage section="logs" />
        </Guard>
      }
    />
    <Route
      path="/observe/traces"
      element={
        <Guard permission="platform.read">
          <ObserveSectionPage section="traces" />
        </Guard>
      }
    />
    <Route
      path="/observe/alerts"
      element={
        <Guard permission="servers.read">
          <AlertRulesPage />
        </Guard>
      }
    />
  </>
);
