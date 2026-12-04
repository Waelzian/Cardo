import {
  AppWindow,
  Boxes,
  CloudUpload,
  Container,
  FileBadge,
  FileCode2,
  FileKey2,
  Fingerprint,
  GitCompareArrows,
  KeyRound,
  Layers,
  LayoutDashboard,
  ListTree,
  Network,
  Puzzle,
  Route,
  Server,
  Settings,
  ShieldCheck,
  Store,
  Terminal,
  UserRound,
  Users,
  UsersRound,
} from "lucide-react";
import { useId } from "react";
import { NavLink } from "react-router-dom";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { hasPermission } from "@/shared/lib/permissions";
import "./Rail.css";

type NavItem = {
  to: string;
  labelKey: MessageKey;
  icon: typeof Users;
  permission?: string;
};

const overview: NavItem[] = [
  { to: "/overview", labelKey: "nav.overview", icon: LayoutDashboard, permission: "platform.read" },
  { to: "/servers", labelKey: "nav.servers", icon: Terminal, permission: "servers.read" },
];

const appStore: NavItem[] = [
  { to: "/apps", labelKey: "nav.apps", icon: Store, permission: "apps.read" },
  { to: "/apps/deployments", labelKey: "nav.appDeployments", icon: Container, permission: "apps.read" },
];

const gateway: NavItem[] = [
  {
    to: "/gateway/registry",
    labelKey: "nav.gatewayRegistry",
    icon: ListTree,
    permission: "gateway.read",
  },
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
  {
    to: "/identity/settings",
    labelKey: "nav.identitySettings",
    icon: Settings,
    permission: "platform.settings.read",
  },
];

const platform: NavItem[] = [
  {
    to: "/platform/settings",
    labelKey: "nav.platformSettings",
    icon: Settings,
    permission: "platform.settings.read",
  },
  {
    to: "/identity/certificate-issuers",
    labelKey: "nav.certificateIssuers",
    icon: FileKey2,
    permission: "platform.settings.read",
  },
];

export function Rail({ compact, close }: { compact: boolean; close: () => void }) {
  const { t } = useI18n();
  const { user } = useSession();
  const id = useId();
  const visible = (items: NavItem[]) =>
    items.filter((item) => !item.permission || hasPermission(user, item.permission));

  const groups = [
    { label: null, items: overview },
    { label: "nav.appStore", items: visible(appStore) },
    { label: "nav.gateway", items: visible(gateway) },
    // 紧急登录没有 IdP access token，身份管理 API 一律不可用。
    { label: "nav.identity", items: user?.breakGlass ? [] : visible(identity) },
    { label: "nav.platform", items: visible(platform) },
  ] as const;

  return (
    <nav className="shell-rail" aria-label={t("nav.primary")}>
      {groups.map(({ label, items }, index) => {
        if (items.length === 0) return null;
        const labelId = label ? `${id}-${index}` : undefined;

        return (
          <div className="shell-rail-group" key={label ?? "overview"}>
            {label && <div id={labelId} className={compact ? "sr-only" : "shell-rail-label"}>{t(label)}</div>}
            <ul aria-labelledby={labelId}>
              {items.map(({ to, labelKey, icon: Icon }) => (
                <li key={to}>
                  <NavLink to={to} onClick={close} title={compact ? t(labelKey) : undefined}>
                    <Icon size={18} strokeWidth={1.5} aria-hidden="true" />
                    <span className={compact ? "sr-only" : undefined}>{t(labelKey)}</span>
                  </NavLink>
                </li>
              ))}
            </ul>
          </div>
        );
      })}
    </nav>
  );
}
