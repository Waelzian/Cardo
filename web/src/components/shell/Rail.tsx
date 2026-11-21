import {
  AppWindow,
  Boxes,
  Fingerprint,
  KeyRound,
  LayoutDashboard,
  PanelLeftClose,
  PanelLeftOpen,
  Settings,
  ShieldCheck,
  Users,
  UsersRound,
} from "lucide-react";
import { NavLink } from "react-router-dom";
import { BrandLogo } from "@/components/brand/BrandLogo";
import { PivotMark } from "@/components/brand/PivotMark";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";
import "./Rail.css";

type NavItem = {
  to: string;
  labelKey: MessageKey;
  icon: typeof Users;
};

const overview: NavItem[] = [{ to: "/overview", labelKey: "nav.overview", icon: LayoutDashboard }];

const identity: NavItem[] = [
  { to: "/identity/users", labelKey: "nav.users", icon: Users },
  { to: "/identity/groups", labelKey: "nav.groups", icon: UsersRound },
  { to: "/identity/roles", labelKey: "nav.roles", icon: ShieldCheck },
  { to: "/identity/clients", labelKey: "nav.clients", icon: AppWindow },
  { to: "/identity/resources", labelKey: "nav.resources", icon: Boxes },
  { to: "/identity/scopes", labelKey: "nav.scopes", icon: Fingerprint },
  { to: "/identity/signing-keys", labelKey: "nav.keys", icon: KeyRound },
];

const platform: NavItem[] = [
  { to: "/identity/settings", labelKey: "nav.settings", icon: Settings },
];

function RailLink({ to, label, icon: Icon }: { to: string; label: string; icon: typeof Users }) {
  return (
    <NavLink to={to} className={({ isActive }) => (isActive ? "is-active" : undefined)}>
      <Icon size={15} strokeWidth={1.5} aria-hidden="true" />
      <span>{label}</span>
      <PivotMark size={12} className="rail-pivot" />
    </NavLink>
  );
}

export function Rail({ collapsed, onToggle }: { collapsed: boolean; onToggle: () => void }) {
  const { t, lang } = useI18n();

  return (
    <aside className="rail">
      <div className="rail-brand">
        <BrandLogo lang={lang} height={26} iconOnly={collapsed} />
        <p className="rail-tagline">{t("brand.tagline")}</p>
      </div>

      <nav className="rail-nav" aria-label={t("nav.primary")}>
        {overview.map((item) => (
          <RailLink key={item.to} to={item.to} icon={item.icon} label={t(item.labelKey)} />
        ))}

        <div className="rail-group">{t("nav.identity")}</div>

        {identity.map((item) => (
          <RailLink key={item.to} to={item.to} icon={item.icon} label={t(item.labelKey)} />
        ))}

        <div className="rail-group">{t("nav.platform")}</div>

        {platform.map((item) => (
          <RailLink key={item.to} to={item.to} icon={item.icon} label={t(item.labelKey)} />
        ))}
      </nav>

      <div className="rail-foot">
        <span className="rail-dot" aria-hidden="true" />
        <span className="rail-env">{t("nav.footer")}</span>
        <button
          type="button"
          className="rail-toggle"
          onClick={onToggle}
          aria-label={collapsed ? t("nav.expand") : t("nav.collapse")}
          title={collapsed ? t("nav.expand") : t("nav.collapse")}
        >
          {collapsed ? (
            <PanelLeftOpen size={15} strokeWidth={1.5} aria-hidden="true" />
          ) : (
            <PanelLeftClose size={15} strokeWidth={1.5} aria-hidden="true" />
          )}
        </button>
      </div>
    </aside>
  );
}
