import { useEffect } from "react";
import { Route, Routes, useLocation } from "react-router-dom";
import { SetupGate } from "@/panel/components/SetupGate";
import { useSession } from "@/panel/hooks/panelSession";
import { PanelLoginPage } from "@/panel/pages/auth/PanelLoginPage";
import { SetupPage } from "@/panel/pages/setup/SetupPage";
import { appRoutes } from "@/panel/routing/appRoutes";
import { gatewayRoutes } from "@/panel/routing/gatewayRoutes";
import { identityRoutes } from "@/panel/routing/identityRoutes";
import { legacyRoutes } from "@/panel/routing/legacyRoutes";
import { nodeRoutes } from "@/panel/routing/nodeRoutes";
import { observeRoutes } from "@/panel/routing/observeRoutes";
import {
  PanelGate,
  PanelIndex,
  RequirePanelAuth,
  SessionExpiryBridge,
} from "@/panel/routing/RouteGuards";

function RouteSessionRefresh() {
  const { pathname } = useLocation();
  const { user, refresh } = useSession();

  useEffect(() => {
    if (user) {
      void refresh();
    }
  }, [pathname]);

  return null;
}

export default function App() {
  return (
    <SetupGate>
      <SessionExpiryBridge />
      <RouteSessionRefresh />
      <Routes>
        <Route path="/setup" element={<SetupPage />} />
        <Route path="/login" element={<PanelLoginPage />} />

        <Route element={<RequirePanelAuth />}>
          <Route element={<PanelGate />}>
            <Route path="/" element={<PanelIndex />} />
            {observeRoutes}
            {nodeRoutes}
            {appRoutes}
            {gatewayRoutes}
            {identityRoutes}
            {legacyRoutes}
          </Route>
        </Route>
      </Routes>
    </SetupGate>
  );
}
