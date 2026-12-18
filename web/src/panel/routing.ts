import type { LucideIcon } from "lucide-react";
import {
  Fingerprint,
  LayoutDashboard,
  Network,
  ScrollText,
  Server,
  ShieldCheck,
  Store,
} from "lucide-react";
import type { MessageKey } from "@/shared/i18n/messages";

export type NavItem = {
  to: string;
  labelKey: MessageKey;
  /** Any one of these permissions makes the item visible (takes precedence). */
  permissions?: string[];
  /** All of these permissions are required; combined with permission/permissions as AND. */
  allPermissions?: string[];
  permission?: string;
  match?: (pathname: string) => boolean;
};

export type NavGroup = {
  labelKey?: MessageKey;
  items: NavItem[];
};

export type NavModule = {
  id: "overview" | "nodes" | "store" | "gateway" | "certificates" | "identity" | "audit";
  to: string;
  labelKey: MessageKey;
  shortLabelKey?: MessageKey;
  icon: LucideIcon;
  /** Any one of these permissions makes the module visible. */
  permissions: string[];
  groups: NavGroup[];
  match: (pathname: string) => boolean;
};

const exact = (to: string) => (pathname: string) => pathname === to;
const prefix = (to: string) => (pathname: string) => pathname === to || pathname.startsWith(`${to}/`);

const nodeDetail = (pathname: string) =>
  pathname === "/nodes"
  || (pathname.startsWith("/nodes/")
    && !["/nodes/deployments", "/nodes/tasks", "/nodes/alerts", "/nodes/agent-updates"]
      .some((path) => pathname === path || pathname.startsWith(`${path}/`)));

export const modules: NavModule[] = [
  {
    id: "overview",
    to: "/overview",
    labelKey: "nav.overview",
    icon: LayoutDashboard,
    permissions: ["platform.read"],
    groups: [],
    match: exact("/overview"),
  },
  {
    id: "nodes",
    to: "/nodes",
    labelKey: "nav.nodes",
    icon: Server,
    permissions: ["servers.read", "apps.read"],
    match: prefix("/nodes"),
    groups: [
      {
        items: [
          { to: "/nodes", labelKey: "nav.nodeList", permission: "servers.read", match: nodeDetail },
          {
            to: "/nodes/deployments",
            labelKey: "nav.nodeDeployments",
            permission: "apps.read",
            match: prefix("/nodes/deployments"),
          },
          { to: "/nodes/tasks", labelKey: "nav.nodeTasks", permission: "servers.read" },
          { to: "/nodes/alerts", labelKey: "nav.nodeAlerts", permission: "servers.read" },
          { to: "/nodes/agent-updates", labelKey: "nav.nodeAgentUpdates", permission: "servers.read" },
        ],
      },
    ],
  },
  {
    id: "store",
    to: "/apps",
    labelKey: "nav.appStore",
    shortLabelKey: "nav.storeShort",
    icon: Store,
    permissions: ["apps.read"],
    match: prefix("/apps"),
    groups: [],
  },
  {
    id: "gateway",
    to: "/gateway/registry",
    labelKey: "nav.gateway",
    icon: Network,
    permissions: ["gateway.read"],
    match: prefix("/gateway"),
    groups: [
      {
        labelKey: "nav.gatewayGroupInstances",
        items: [
          { to: "/gateway/registry", labelKey: "nav.gatewayRegistry", permission: "gateway.read" },
          { to: "/gateway/releases", labelKey: "nav.gatewayReleases", permission: "gateway.read" },
          { to: "/gateway/drift", labelKey: "nav.gatewayDrift", permission: "gateway.read" },
        ],
      },
      {
        labelKey: "nav.gatewayGroupTraffic",
        items: [
          { to: "/gateway/applications", labelKey: "nav.gatewayApplications", permission: "gateway.read" },
          { to: "/gateway/routes", labelKey: "nav.gatewayRoutes", permission: "gateway.read" },
          { to: "/gateway/upstreams", labelKey: "nav.gatewayUpstreams", permission: "gateway.read" },
          { to: "/gateway/consumers", labelKey: "nav.gatewayConsumers", permission: "gateway.read" },
        ],
      },
      {
        labelKey: "nav.gatewayGroupExtensions",
        items: [
          { to: "/gateway/global-plugins", labelKey: "nav.gatewayGlobalPlugins", permission: "gateway.read" },
          { to: "/gateway/plugin-packs", labelKey: "nav.gatewayPluginPacks", permission: "gateway.read" },
          { to: "/gateway/native-resources", labelKey: "nav.gatewayNativeResources", permission: "gateway.read" },
        ],
      },
    ],
  },
  {
    id: "certificates",
    to: "/certificates",
    labelKey: "nav.certificates",
    icon: ShieldCheck,
    permissions: ["certificates.read"],
    match: prefix("/certificates"),
    groups: [
      {
        items: [
          {
            to: "/certificates",
            labelKey: "nav.certificateCenter",
            permission: "certificates.read",
            match: exact("/certificates"),
          },
          {
            to: "/certificates/bindings",
            labelKey: "nav.gatewayCertificateBindings",
            allPermissions: ["certificates.read", "gateway.read"],
            match: prefix("/certificates/bindings"),
          },
        ],
      },
    ],
  },
  {
    id: "identity",
    to: "/identity/users",
    labelKey: "nav.identity",
    icon: Fingerprint,
    permissions: [
      "users.read",
      "groups.read",
      "roles.read",
      "clients.read",
      "resources.read",
      "signing_keys.read",
      "platform.settings.read",
    ],
    match: prefix("/identity"),
    groups: [
      {
        items: [
          { to: "/identity/users", labelKey: "nav.users", permission: "users.read" },
          { to: "/identity/groups", labelKey: "nav.groups", permission: "groups.read" },
          { to: "/identity/roles", labelKey: "nav.roles", permission: "roles.read" },
          { to: "/identity/clients", labelKey: "nav.clients", permission: "clients.read" },
          { to: "/identity/resources", labelKey: "nav.resources", permission: "resources.read" },
          { to: "/identity/scopes", labelKey: "nav.scopes", permission: "resources.read" },
          { to: "/identity/signing-keys", labelKey: "nav.keys", permission: "signing_keys.read" },
          { to: "/identity/settings", labelKey: "nav.identitySettings", permission: "platform.settings.read" },
        ],
      },
    ],
  },
  {
    id: "audit",
    to: "/audit",
    labelKey: "nav.auditModule",
    icon: ScrollText,
    permissions: ["audit.read", "gateway.read", "platform.read"],
    match: prefix("/audit"),
    groups: [
      {
        items: [
          { to: "/audit", labelKey: "nav.audit", permission: "audit.read", match: exact("/audit") },
          { to: "/audit/observability", labelKey: "nav.gatewayObservability", permission: "platform.read" },
          { to: "/audit/realtime", labelKey: "nav.realtimeMap", permission: "gateway.read" },
          { to: "/audit/live", labelKey: "nav.liveObserve", permission: "platform.read" },
        ],
      },
    ],
  },
];

export const settingsItem: NavItem = {
  to: "/settings",
  labelKey: "nav.platformSettings",
  permission: "platform.settings.read",
};

export function itemMatches(item: NavItem, pathname: string): boolean {
  return item.match ? item.match(pathname) : pathname === item.to;
}

/** Item-level gate: `permissions` is any-of, `permission` is a single requirement. */
export function itemVisible(item: NavItem, can: (permission: string) => boolean): boolean {
  if (item.allPermissions && !item.allPermissions.every(can)) {
    return false;
  }

  if (item.permissions) {
    return item.permissions.some(can);
  }

  return !item.permission || can(item.permission);
}

export function findModule(pathname: string): NavModule | undefined {
  return modules.find((module) => module.match(pathname));
}

export function findActiveItem(pathname: string): NavItem | undefined {
  const module = findModule(pathname);
  if (!module) {
    return undefined;
  }

  for (const group of module.groups) {
    for (const item of group.items) {
      if (itemMatches(item, pathname)) {
        return item;
      }
    }
  }

  return undefined;
}

export function findActiveGroup(pathname: string): NavGroup | undefined {
  const module = findModule(pathname);
  if (!module) {
    return undefined;
  }

  return module.groups.find((group) => group.items.some((item) => itemMatches(item, pathname)));
}

export function moduleVisible(module: NavModule, can: (permission: string) => boolean): boolean {
  return module.permissions.some(can)
    && (module.groups.length === 0
      || module.groups.some((group) => group.items.some((item) => itemVisible(item, can))));
}

export function moduleHome(module: NavModule, can: (permission: string) => boolean): string {
  for (const group of module.groups) {
    for (const item of group.items) {
      if (itemVisible(item, can)) {
        return item.to;
      }
    }
  }

  return module.to;
}

export function moduleSubnavCount(module: NavModule, can: (permission: string) => boolean): number {
  return module.groups.reduce(
    (count, group) => count + group.items.filter((item) => itemVisible(item, can)).length,
    0,
  );
}

export function hasSubnav(pathname: string, can: (permission: string) => boolean): boolean {
  const module = findModule(pathname);
  return Boolean(module && moduleSubnavCount(module, can) > 1);
}
