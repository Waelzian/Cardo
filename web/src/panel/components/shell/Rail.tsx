import { Moon, Settings, Sun } from "lucide-react";
import { Link, useLocation } from "react-router-dom";
import { useSession } from "@/panel/hooks/panelSession";
import { moduleHome, modules, moduleVisible, settingsItem } from "@/panel/routing";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { toggleTheme, useTheme } from "@/shared/theme/theme";
import { AccountMenu } from "./AccountMenu";
import "./Rail.css";

export function Rail() {
  const { t } = useI18n();
  const { pathname } = useLocation();
  const { user, logout } = useSession();
  const theme = useTheme();
  const can = (permission: string) => hasPermission(user, permission);
  const visible = modules.filter((module) =>
    moduleVisible(module, can) && !(user?.breakGlass && module.id === "identity"));

  return (
    <nav className="shell-rail" aria-label={t("nav.primary")}>
      <div className="shell-rail-items">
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
      </div>

      <div className="shell-rail-foot">
        {settingsItem.permission && can(settingsItem.permission) ? (
          <Link
            to={settingsItem.to}
            className="shell-rail-link shell-rail-settings"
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
          onClick={toggleTheme}
          aria-label={t(theme === "day" ? "nav.themeToNight" : "nav.themeToDay")}
          title={t(theme === "day" ? "nav.themeToNight" : "nav.themeToDay")}
        >
          {theme === "day"
            ? <Moon size={20} strokeWidth={1.75} aria-hidden="true" />
            : <Sun size={20} strokeWidth={1.75} aria-hidden="true" />}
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
