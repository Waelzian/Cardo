import { useEffect, useState } from "react";
import { Outlet, useLocation } from "react-router-dom";
import { DeploymentScopeProvider } from "@/hooks/deploymentScope";
import { useSession } from "@/hooks/session";
import { hasPermission } from "@/lib/permissions";
import { Rail } from "./Rail";
import { TopBar } from "./TopBar";
import "./AppShell.css";

export function AppShell() {
  const [collapsed, setCollapsed] = useState(false);
  const { pathname } = useLocation();
  const { user } = useSession();
  const gatewayScope = pathname.startsWith("/gateway") && hasPermission(user, "gateway.read");

  useEffect(() => {
    const query = window.matchMedia("(max-width: 1180px)");
    const apply = () => setCollapsed(query.matches);
    apply();
    query.addEventListener("change", apply);
    return () => query.removeEventListener("change", apply);
  }, []);

  return (
    <div className={`shell${collapsed ? " is-collapsed" : ""}`}>
      <Rail collapsed={collapsed} onToggle={() => setCollapsed((value) => !value)} />
      <DeploymentScopeProvider enabled={gatewayScope}>
        <div className="shell-main">
          <TopBar />
          <main className="shell-content">
            <Outlet />
          </main>
        </div>
      </DeploymentScopeProvider>
    </div>
  );
}
