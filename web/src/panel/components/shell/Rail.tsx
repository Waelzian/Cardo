import { Layers, Moon, Settings, Sun } from "lucide-react";
import { useRef, type MouseEvent } from "react";
import { Link, useLocation } from "react-router-dom";
import { useEnvironmentScope } from "@/panel/hooks/environmentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { moduleHome, modules, moduleVisible, settingsItem } from "@/panel/routing";
import { useSlidingIndicator } from "@/shared/hooks/useSlidingIndicator";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { withThemeReveal } from "@/shared/lib/motion";
import { toggleTheme, useTheme } from "@/shared/theme/theme";
import { AccountMenu } from "./AccountMenu";
import "./Rail.css";

export function Rail() {
  const { t } = useI18n();
  const { pathname } = useLocation();
  const { user, logout } = useSession();
  const { canManageAny } = useEnvironmentScope();
  const theme = useTheme();
  const can = (permission: string) => hasPermission(user, permission);
  const visible = modules.filter((module) =>
    moduleVisible(module, can) && !(user?.breakGlass && module.id === "identity"));
  const items = useRef<HTMLDivElement>(null);
  // 道岔：活动条跟着当前模块移动。权限变化会改变轨道项数量，需要一并复测。
  const blade = useSlidingIndicator(items, '[aria-current="page"]', [
    pathname,
    visible.map((module) => module.id).join(","),
  ]);

  function switchTheme(event: MouseEvent<HTMLButtonElement>) {
    const rect = event.currentTarget.getBoundingClientRect();
    withThemeReveal(toggleTheme, { x: rect.left + rect.width / 2, y: rect.top + rect.height / 2 });
  }

  return (
    <nav className="shell-rail" aria-label={t("nav.primary")}>
      <div className="shell-rail-items" ref={items}>
        {visible.map((module) => {
          const Icon = module.icon;
          const active = module.match(pathname);

          return (
            <Link
              key={module.id}
              to={moduleHome(module, can)}
              className="shell-rail-link"
              aria-current={active ? "page" : undefined}
              title={t(module.labelKey)}
            >
              <Icon size={20} strokeWidth={1.75} aria-hidden="true" />
              <span>{t(module.shortLabelKey ?? module.labelKey)}</span>
            </Link>
          );
        })}
        {blade ? <span className="shell-rail-blade" aria-hidden="true" style={blade.box} /> : null}
      </div>

      <div className="shell-rail-foot">
        {canManageAny ? (
          <Link
            to="/environments"
            className="shell-rail-link shell-rail-link--static"
            aria-current={pathname === "/environments" ? "page" : undefined}
            title={t("nav.environmentsTitle")}
          >
            <Layers size={20} strokeWidth={1.75} aria-hidden="true" />
            <span>{t("nav.environments")}</span>
          </Link>
        ) : null}

        {settingsItem.permission && can(settingsItem.permission) ? (
          <Link
            to={settingsItem.to}
            className="shell-rail-link shell-rail-link--static"
            aria-current={pathname === settingsItem.to ? "page" : undefined}
            title={t(settingsItem.labelKey)}
          >
            <Settings size={20} strokeWidth={1.75} aria-hidden="true" />
            <span>{t("nav.settings")}</span>
          </Link>
        ) : null}

        <button
          type="button"
          className="shell-rail-link shell-rail-theme"
          onClick={switchTheme}
          aria-label={t(theme === "day" ? "nav.themeToNight" : "nav.themeToDay")}
          title={t(theme === "day" ? "nav.themeToNight" : "nav.themeToDay")}
        >
          {/* 枢：日月图标绕轴转进来。 */}
          <span className="m-pivot-in" key={theme}>
            {theme === "day"
              ? <Moon size={20} strokeWidth={1.75} aria-hidden="true" />
              : <Sun size={20} strokeWidth={1.75} aria-hidden="true" />}
          </span>
        </button>

        <AccountMenu
          name={user?.displayName ?? user?.userName ?? "—"}
          issuer={user?.idpIssuer ?? ""}
          onSignOut={() => { void logout(); }}
        />
      </div>
    </nav>
  );
}
