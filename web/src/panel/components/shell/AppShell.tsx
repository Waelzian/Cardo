import { Outlet, useLocation } from "react-router-dom";
import { DeploymentScopeProvider } from "@/panel/hooks/deploymentScope";
import { EnvironmentScopeProvider } from "@/panel/hooks/environmentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { modules, hasSubnav } from "@/panel/routing";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { Rail } from "./Rail";
import { PlatformHealthBanner } from "./PlatformHealthBanner";
import { ShellFrame } from "./ShellFrame";
import { SubNav } from "./SubNav";
import { TopBar } from "./TopBar";

export function AppShell() {
  const { pathname } = useLocation();
  const { user, unavailable, logout } = useSession();
  const { t } = useI18n();
  const can = (permission: string) => hasPermission(user, permission);
  const gatewayScope = can("gateway.read")
    && ((pathname.startsWith("/gateway") && pathname !== "/gateway/registry")
      || (pathname === "/certificates/bindings" && can("certificates.read")));
  const subnav = hasSubnav(pathname, can);
  const module = modules.find((item) => item.match(pathname));

  return (
    <EnvironmentScopeProvider>
      <DeploymentScopeProvider enabled={gatewayScope}>
        <ShellFrame
          hasSubnav={subnav}
          moduleLabel={module ? t(module.labelKey) : undefined}
          navigation={<Rail />}
          subnav={<SubNav />}
          toolbar={<TopBar />}
        >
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
          <PlatformHealthBanner />
          <Outlet />
        </ShellFrame>
      </DeploymentScopeProvider>
    </EnvironmentScopeProvider>
  );
}
