import { Outlet, useLocation } from "react-router-dom";
import { DeploymentScopeProvider } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { Rail } from "./Rail";
import { ShellFrame } from "./ShellFrame";
import { TopBar } from "./TopBar";

export function AppShell() {
  const { pathname } = useLocation();
  const { user, unavailable, logout } = useSession();
  const { t } = useI18n();
  const gatewayScope = pathname.startsWith("/gateway")
    && !pathname.startsWith("/gateway/registry")
    && hasPermission(user, "gateway.read");
  const focusMode = pathname === "/overview"
    || pathname.startsWith("/apps")
    || pathname.startsWith("/identity")
    || pathname === "/gateway/registry"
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
        {user?.breakGlass ? (
          <div className="shell-break-glass" role="status">
            <span>{t("breakGlass.banner")}</span>
            <button type="button" onClick={() => { void logout(); }}>
              {t("breakGlass.exit")}
            </button>
          </div>
        ) : null}
        {unavailable ? (
          <div className="shell-service-alert" role="status">{t("serviceUnavailable.banner")}</div>
        ) : null}
        {focusMode ? <Outlet /> : <div className="shell-legacy-content"><Outlet /></div>}
      </ShellFrame>
    </DeploymentScopeProvider>
  );
}
