import {
  Activity,
  Boxes,
  Fingerprint,
  LayoutDashboard,
  Network,
  ScrollText,
  Server,
  ShieldCheck,
} from "lucide-react";
import type { NavItem, NavModule } from "./navTypes";

const exact = (to: string) => (pathname: string) => pathname === to;
const prefix = (to: string) => (pathname: string) => pathname === to || pathname.startsWith(`${to}/`);

const nodeDetail = (pathname: string) =>
  pathname === "/nodes"
  || (pathname.startsWith("/nodes/")
    && !["/nodes/tasks", "/nodes/agent-updates"]
      .some((path) => pathname === path || pathname.startsWith(`${path}/`)));

const appStoreMatch = (pathname: string) =>
  pathname === "/apps/store" || pathname.startsWith("/apps/packages/");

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
    id: "observe",
    to: "/observe/gateways",
    labelKey: "nav.observe",
    icon: Activity,
    permissions: ["platform.read", "gateway.read", "servers.read"],
    match: prefix("/observe"),
    groups: [
      {
        labelKey: "nav.observeGroupMonitor",
        items: [
          { to: "/observe/gateways", labelKey: "nav.observeGateways", permission: "platform.read" },
          { to: "/observe/network", labelKey: "nav.observeNetwork", permission: "platform.read" },
          { to: "/observe/realtime", labelKey: "nav.realtimeMap", permission: "gateway.read" },
        ],
      },
      {
        labelKey: "nav.observeGroupTelemetry",
        items: [
          { to: "/observe/logs", labelKey: "nav.observeLogs", permission: "platform.read" },
          { to: "/observe/traces", labelKey: "nav.observeTraces", permission: "platform.read" },
        ],
      },
      {
        labelKey: "nav.observeGroupAlerts",
        items: [
          { to: "/observe/alerts", labelKey: "nav.observeAlerts", permission: "servers.read" },
        ],
      },
    ],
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
          { to: "/nodes/agent-updates", labelKey: "nav.nodeAgentUpdates", permission: "servers.read" },
        ],
      },
    ],
  },
  {
    id: "apps",
    to: "/apps/deployments",
    labelKey: "nav.apps",
    icon: Boxes,
    permissions: ["apps.read"],
    match: prefix("/apps"),
    groups: [
      {
        items: [
          {
            to: "/apps/deployments",
            labelKey: "nav.deploymentList",
            permission: "apps.read",
            match: prefix("/apps/deployments"),
          },
          {
            to: "/apps/store",
            labelKey: "nav.appStore",
            permission: "apps.read",
            match: appStoreMatch,
          },
        ],
      },
    ],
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
        labelKey: "nav.identityGroupAccess",
        items: [
          { to: "/identity/users", labelKey: "nav.users", permission: "users.read" },
          { to: "/identity/groups", labelKey: "nav.groups", permission: "groups.read" },
          { to: "/identity/roles", labelKey: "nav.roles", permission: "roles.read" },
        ],
      },
      {
        labelKey: "nav.identityGroupProtocol",
        items: [
          { to: "/identity/clients", labelKey: "nav.clients", permission: "clients.read" },
          { to: "/identity/resources", labelKey: "nav.resources", permission: "resources.read" },
          { to: "/identity/scopes", labelKey: "nav.scopes", permission: "resources.read" },
          { to: "/identity/signing-keys", labelKey: "nav.keys", permission: "signing_keys.read" },
        ],
      },
      {
        labelKey: "nav.identityGroupSettings",
        items: [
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
    permissions: ["audit.read"],
    match: exact("/audit"),
    groups: [],
  },
];

export const settingsItem: NavItem = {
  to: "/settings",
  labelKey: "nav.platformSettings",
  permission: "platform.settings.read",
};

