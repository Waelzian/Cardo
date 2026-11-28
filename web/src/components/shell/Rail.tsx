import {
  AppWindow,
  Boxes,
  CloudUpload,
  FileBadge,
  FileCode2,
  FileKey2,
  Fingerprint,
  GitCompareArrows,
  KeyRound,
  Layers,
  LayoutDashboard,
  Network,
  PanelLeftClose,
  PanelLeftOpen,
  Puzzle,
  Route,
  Server,
  Settings,
  ShieldCheck,
  UserRound,
  Users,
  UsersRound,
} from "lucide-react";
import { NavLink } from "react-router-dom";
import { BrandLogo } from "@/components/brand/BrandLogo";
import { PivotMark } from "@/components/brand/PivotMark";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";
import { hasPermission } from "@/lib/permissions";
import "./Rail.css";

type NavItem = {
  to: string;
  labelKey: MessageKey;
  icon: typeof Users;
  permission?: string;
};

const overview: NavItem[] = [
  { to: "/overview", labelKey: "nav.overview", icon: LayoutDashboard, permission: "platform.read" },
];

const gateway: NavItem[] = [
  {
    to: "/gateway/environments",
    labelKey: "nav.gatewayEnvironments",
    icon: Network,
    permission: "gateway.read",
  },
  {
    to: "/gateway/applications",
    labelKey: "nav.gatewayApplications",
    icon: Layers,
    permission: "gateway.read",
  },
  { to: "/gateway/routes", labelKey: "nav.gatewayRoutes", icon: Route, permission: "gateway.read" },
  {
    to: "/gateway/upstreams",
    labelKey: "nav.gatewayUpstreams",
    icon: Server,
    permission: "gateway.read",
  },
  {
    to: "/gateway/certificates",
    labelKey: "nav.gatewayCertificates",
    icon: FileBadge,
    permission: "gateway.read",
  },
  {
    to: "/gateway/consumers",
    labelKey: "nav.gatewayConsumers",
    icon: UserRound,
    permission: "gateway.read",
  },
  {
    to: "/gateway/global-plugins",
    labelKey: "nav.gatewayGlobalPlugins",
    icon: Puzzle,
    permission: "gateway.read",
  },
  {
    to: "/gateway/plugin-packs",
    labelKey: "nav.gatewayPluginPacks",
    icon: Boxes,
    permission: "gateway.read",
  },
  {
    to: "/gateway/native-resources",
    labelKey: "nav.gatewayNativeResources",
    icon: FileCode2,
    permission: "gateway.read",
  },
  {
    to: "/gateway/releases",
    labelKey: "nav.gatewayReleases",
    icon: CloudUpload,
    permission: "gateway.read",
  },
  {
    to: "/gateway/drift",
    labelKey: "nav.gatewayDrift",
    icon: GitCompareArrows,
    permission: "gateway.read",
  },
];

const identity: NavItem[] = [
  { to: "/identity/users", labelKey: "nav.users", icon: Users, permission: "users.read" },
  { to: "/identity/groups", labelKey: "nav.groups", icon: UsersRound, permission: "groups.read" },
  { to: "/identity/roles", labelKey: "nav.roles", icon: ShieldCheck, permission: "roles.read" },
  { to: "/identity/clients", labelKey: "nav.clients", icon: AppWindow, permission: "clients.read" },
  { to: "/identity/resources", labelKey: "nav.resources", icon: Boxes, permission: "resources.read" },
  { to: "/identity/scopes", labelKey: "nav.scopes", icon: Fingerprint, permission: "resources.read" },
  {
    to: "/identity/signing-keys",
    labelKey: "nav.keys",
    icon: KeyRound,
    permission: "signing_keys.read",
  },
];

const platform: NavItem[] = [
  {
    to: "/identity/certificate-issuers",
    labelKey: "nav.certificateIssuers",
    icon: FileKey2,
    permission: "platform.settings.read",
  },
  {
    to: "/identity/settings",
    labelKey: "nav.settings",
    icon: Settings,
    permission: "platform.settings.read",
  },
];

function RailLink({ item, label }: { item: NavItem; label: string }) {
  const Icon = item.icon;

  return (
    <NavLink to={item.to} className={({ isActive }) => (isActive ? "is-active" : undefined)}>
      <Icon size={15} strokeWidth={1.5} aria-hidden="true" />
      <span>{label}</span>
      <PivotMark size={12} className="rail-pivot" />
    </NavLink>
  );
}

export function Rail({ collapsed, onToggle }: { collapsed: boolean; onToggle: () => void }) {
  const { t, lang } = useI18n();
  const { user } = useSession();

  const visible = (items: NavItem[]) =>
    items.filter((item) => !item.permission || hasPermission(user, item.permission));

  const identityItems = visible(identity);
  const gatewayItems = visible(gateway);
  const platformItems = visible(platform);

  return (
    <aside className="rail">
      <div className="rail-brand">
        <BrandLogo lang={lang} height={26} iconOnly={collapsed} />
        <p className="rail-tagline">{t("app.tagline")}</p>
      </div>

      <nav className="rail-nav" aria-label={t("nav.primary")}>
        {overview.map((item) => (
          <RailLink key={item.to} item={item} label={t(item.labelKey)} />
        ))}

        {gatewayItems.length > 0 ? <div className="rail-group">{t("nav.gateway")}</div> : null}

        {gatewayItems.map((item) => (
          <RailLink key={item.to} item={item} label={t(item.labelKey)} />
        ))}

        {identityItems.length > 0 ? <div className="rail-group">{t("nav.identity")}</div> : null}

        {identityItems.map((item) => (
          <RailLink key={item.to} item={item} label={t(item.labelKey)} />
        ))}

        {platformItems.length > 0 ? <div className="rail-group">{t("nav.platform")}</div> : null}

        {platformItems.map((item) => (
          <RailLink key={item.to} item={item} label={t(item.labelKey)} />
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
