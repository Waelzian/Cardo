import { Route, Routes } from "react-router-dom";
import { SetupGate } from "@/panel/components/SetupGate";
import { PanelLoginPage } from "@/panel/pages/auth/PanelLoginPage";
import { SetupPage } from "@/panel/pages/setup/SetupPage";
import { gatewayRoutes } from "@/panel/routing/gatewayRoutes";
import { identityRoutes } from "@/panel/routing/identityRoutes";
import { legacyRoutes } from "@/panel/routing/legacyRoutes";
import { nodeRoutes } from "@/panel/routing/nodeRoutes";
import {
  PanelGate,
  PanelIndex,
  RequirePanelAuth,
  SessionExpiryBridge,
} from "@/panel/routing/RouteGuards";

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
            {nodeRoutes}
            {gatewayRoutes}
            {identityRoutes}
            {legacyRoutes}
          </Route>
        </Route>
      </Routes>
    </SetupGate>
  );
}
