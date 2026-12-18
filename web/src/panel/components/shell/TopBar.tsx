import { ChevronRight } from "lucide-react";
import { Link, useLocation } from "react-router-dom";
import { findActiveGroup, findActiveItem, findModule, moduleHome, settingsItem } from "@/panel/routing";
import { LanguageToggle } from "@/shared/components/LanguageToggle";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useSession } from "@/panel/hooks/panelSession";
import { hasPermission } from "@/shared/lib/permissions";
import { DeploymentScopeSelect } from "./DeploymentScopeSelect";
import { EnvironmentScopeSelect } from "./EnvironmentScopeSelect";
import "./TopBar.css";

const scopePaths = new Set([
  "/gateway/applications",
  "/gateway/routes",
  "/gateway/upstreams",
  "/gateway/consumers",
  "/gateway/global-plugins",
  "/gateway/plugin-packs",
  "/gateway/native-resources",
  "/gateway/releases",
  "/gateway/drift",
]);

const scopedPaths = new Set([
  "/certificates/bindings",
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
  const environmentsActive = pathname === "/environments";
  const showDeploymentScope = (module?.id === "gateway" && scopePaths.has(pathname))
    || scopedPaths.has(pathname);

  return (
    <>
      <nav className="shell-crumb" aria-label={t("nav.breadcrumb")}>
        {/* key 绑定路径：换页时面包屑交叉淡入，而不是硬切。 */}
        <span className="shell-crumb__trail m-enter" key={pathname}>
          {module ? (
            module.groups.length === 0 ? (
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
          ) : environmentsActive ? (
            <span aria-current="page">{t("nav.environmentsTitle")}</span>
          ) : (
            <span aria-current="page">{t("notFound.title")}</span>
          )}
        </span>
      </nav>

      <div className="shell-toolbar-context shell-toolbar-context--multi">
        <EnvironmentScopeSelect />
        {showDeploymentScope ? <DeploymentScopeSelect /> : null}
      </div>

      <LanguageToggle />
    </>
  );
}
