import type { LucideIcon } from "lucide-react";
import {
  Container,
  Fingerprint,
  LayoutDashboard,
  Network,
  ScrollText,
  Server,
  Store,
} from "lucide-react";
import type { MessageKey } from "@/shared/i18n/messages";

export type NavItem = {
  to: string;
  labelKey: MessageKey;
  permission?: string;
  match?: (pathname: string) => boolean;
};

export type NavGroup = {
  labelKey?: MessageKey;
  items: NavItem[];
};

export type NavModule = {
  id: "overview" | "nodes" | "store" | "deployments" | "gateway" | "identity" | "audit";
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
    && !["/nodes/tasks", "/nodes/alerts", "/nodes/agent-updates"].some((path) => pathname.startsWith(path)));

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
    permissions: ["servers.read"],
    match: prefix("/nodes"),
    groups: [
      {
        items: [
          { to: "/nodes", labelKey: "nav.nodeList", permission: "servers.read", match: nodeDetail },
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
    groups: [
      {
        items: [
          { to: "/apps", labelKey: "nav.apps", permission: "apps.read", match: prefix("/apps") },
        ],
      },
    ],
  },
  {
    id: "deployments",
    to: "/deployments",
    labelKey: "nav.deployments",
    icon: Container,
    permissions: ["apps.read"],
    match: prefix("/deployments"),
    groups: [
      {
        items: [
          { to: "/deployments", labelKey: "nav.deploymentList", permission: "apps.read", match: prefix("/deployments") },
        ],
      },
    ],
  },
  {
    id: "gateway",
    to: "/gateway/registry",
    labelKey: "nav.gateway",
    icon: Network,
    permissions: ["gateway.read", "certificates.read"],
    match: prefix("/gateway"),
    groups: [
      {
        labelKey: "nav.gatewayGroupInstances",
        items: [
          { to: "/gateway/registry", labelKey: "nav.gatewayRegistry", permission: "gateway.read" },
          { to: "/gateway/environments", labelKey: "nav.gatewayEnvironments", permission: "gateway.read" },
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
      {
        labelKey: "nav.gatewayGroupTls",
        items: [
          { to: "/gateway/certificates", labelKey: "nav.certificateCenter", permission: "certificates.read" },
          {
            to: "/gateway/certificate-bindings",
            labelKey: "nav.gatewayCertificateBindings",
            permission: "gateway.read",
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
    permissions: ["audit.read", "platform.read", "gateway.read"],
    match: prefix("/audit"),
    groups: [
      {
        items: [
          { to: "/audit", labelKey: "nav.audit", permission: "audit.read", match: exact("/audit") },
          {
            to: "/audit/observability",
            labelKey: "nav.gatewayObservability",
            permission: "platform.read",
          },
          { to: "/audit/realtime", labelKey: "nav.realtimeMap", permission: "gateway.read" },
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
      || module.groups.some((group) => group.items.some((item) => !item.permission || can(item.permission))));
}

export function moduleHome(module: NavModule, can: (permission: string) => boolean): string {
  for (const group of module.groups) {
    for (const item of group.items) {
      if (!item.permission || can(item.permission)) {
        return item.to;
      }
    }
  }

  return module.to;
}

export function moduleSubnavCount(module: NavModule, can: (permission: string) => boolean): number {
  return module.groups.reduce(
    (count, group) => count + group.items.filter((item) => !item.permission || can(item.permission)).length,
    0,
  );
}

export function hasSubnav(pathname: string, can: (permission: string) => boolean): boolean {
  const module = findModule(pathname);
  return Boolean(module && moduleSubnavCount(module, can) > 1);
}
