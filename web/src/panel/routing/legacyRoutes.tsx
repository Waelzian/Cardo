import { Navigate, Route, useLocation } from "react-router-dom";
import { NotFoundPage } from "@/panel/pages/NotFoundPage";
import { LegacyRedirect } from "./RouteGuards";

function LegacyLiveRedirect() {
  const { search } = useLocation();
  const params = new URLSearchParams(search);
  const tab = params.get("tab");
  params.delete("tab");
  const target = tab === "traces"
    ? "/observe/traces"
    : tab === "traffic"
      ? "/observe/network"
      : "/observe/logs";
  const nextSearch = params.toString();
  return <Navigate to={`${target}${nextSearch ? `?${nextSearch}` : ""}`} replace />;
}

export const legacyRoutes = (
  <>
    <Route path="/servers/*" element={<LegacyRedirect from="/servers" to="/nodes" />} />
    <Route
      path="/nodes/deployments/*"
      element={<LegacyRedirect from="/nodes/deployments" to="/apps/deployments" />}
    />
    <Route
      path="/deployments/*"
      element={<LegacyRedirect from="/deployments" to="/apps/deployments" />}
    />
    <Route path="/nodes/alerts" element={<LegacyRedirect from="/nodes/alerts" to="/observe/alerts" />} />
    <Route
      path="/audit/observability/*"
      element={<LegacyRedirect from="/audit/observability" to="/observe/gateways" />}
    />
    <Route path="/audit/realtime" element={<LegacyRedirect from="/audit/realtime" to="/observe/realtime" />} />
    <Route path="/audit/live" element={<LegacyLiveRedirect />} />
    <Route path="/realtime" element={<LegacyRedirect from="/realtime" to="/observe/realtime" />} />
    <Route path="/security-audit" element={<LegacyRedirect from="/security-audit" to="/audit" />} />
    <Route
      path="/gateway/observability/*"
      element={<LegacyRedirect from="/gateway/observability" to="/observe/gateways" />}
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
