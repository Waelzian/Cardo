import { Outlet, useLocation } from "react-router-dom";
import { DeploymentScopeProvider } from "@/hooks/deploymentScope";
import { useSession } from "@/hooks/session";
import { hasPermission } from "@/lib/permissions";
import { Rail } from "./Rail";
import { ShellFrame } from "./ShellFrame";
import { TopBar } from "./TopBar";

export function AppShell() {
  const { pathname } = useLocation();
  const { user } = useSession();
  const gatewayScope = pathname.startsWith("/gateway") && hasPermission(user, "gateway.read");
  const focusMode = pathname === "/overview"
    || pathname.startsWith("/identity")
    || pathname === "/gateway/routes"
    || pathname === "/gateway/environments"
    || pathname === "/gateway/applications"
    || pathname === "/gateway/releases"
    || pathname === "/gateway/drift"
    || pathname === "/gateway/native-resources"
    || pathname === "/gateway/upstreams"
    || pathname === "/gateway/certificates"
    || pathname === "/gateway/consumers"
    || pathname === "/gateway/global-plugins"
    || pathname === "/gateway/plugin-packs";

  return (
    <DeploymentScopeProvider enabled={gatewayScope}>
      <ShellFrame focusMode={focusMode} renderNavigation={(state) => <Rail {...state} />} toolbar={<TopBar />}>
        {focusMode ? <Outlet /> : <div className="shell-legacy-content"><Outlet /></div>}
      </ShellFrame>
    </DeploymentScopeProvider>
  );
}
