import { Navigate, Route } from "react-router-dom";
import { NotFoundPage } from "@/panel/pages/NotFoundPage";
import { LegacyRedirect } from "./RouteGuards";

export const legacyRoutes = (
  <>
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
  </>
);
