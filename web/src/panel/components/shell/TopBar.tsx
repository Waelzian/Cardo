import { ChevronRight } from "lucide-react";
import { Link, useLocation } from "react-router-dom";
import { findActiveGroup, findActiveItem, findModule, moduleHome, settingsItem } from "@/panel/routing";
import { LanguageToggle } from "@/shared/components/LanguageToggle";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useSession } from "@/panel/hooks/panelSession";
import { hasPermission } from "@/shared/lib/permissions";
import { DeploymentScopeSelect } from "./DeploymentScopeSelect";
import "./TopBar.css";

const scopePaths = new Set([
  "/gateway/environments",
  "/gateway/applications",
  "/gateway/routes",
  "/gateway/upstreams",
  "/gateway/certificate-bindings",
  "/gateway/consumers",
  "/gateway/global-plugins",
  "/gateway/plugin-packs",
  "/gateway/native-resources",
  "/gateway/releases",
  "/gateway/drift",
]);

export function TopBar() {
  const { t } = useI18n();
  const { pathname } = useLocation();
  const { user } = useSession();
  const can = (permission: string) => hasPermission(user, permission);
  const module = findModule(pathname);
  const group = findActiveGroup(pathname);
  const item = findActiveItem(pathname);
  const settingsActive = pathname === settingsItem.to;

  return (
    <>
      <nav className="shell-crumb" aria-label={t("nav.breadcrumb")}>
        {module ? (
          module.id === "overview" ? (
            <span aria-current="page">{t(module.labelKey)}</span>
          ) : (
            <>
              <Link to={moduleHome(module, can)}>{t(module.labelKey)}</Link>
              {group?.labelKey ? (
                <>
                  <ChevronRight size={14} strokeWidth={1.5} aria-hidden="true" />
                  <span>{t(group.labelKey)}</span>
                </>
              ) : null}
              <ChevronRight size={14} strokeWidth={1.5} aria-hidden="true" />
              <span aria-current="page">{t(item?.labelKey ?? module.labelKey)}</span>
            </>
          )
        ) : settingsActive ? (
          <span aria-current="page">{t(settingsItem.labelKey)}</span>
        ) : (
          <span aria-current="page">{t("notFound.title")}</span>
        )}
      </nav>

      {module?.id === "gateway" && scopePaths.has(pathname) ? (
        <div className="shell-toolbar-context"><DeploymentScopeSelect /></div>
      ) : null}

      <LanguageToggle />
    </>
  );
}
