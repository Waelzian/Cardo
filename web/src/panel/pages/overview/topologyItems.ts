import type {
  AppDeploymentSummary,
  GatewayRegistryEntry,
  RealtimeGatewayLoad,
  Server,
  ServerMetricSample,
} from "@/shared/api/types";
import type { MessageKey } from "@/shared/i18n/messages";
import { isOnline } from "../servers/serverFormat";
import type { RealtimeMapState } from "../realtime/useRealtimeMapStream";
import {
  APP_HEALTH,
  APP_STATUS,
  appTone,
  bytes,
  bytesRate,
  formatQps,
  GATEWAY_HEALTH,
  healthTone,
  percent,
  SERVER_STATUS,
  text,
  type Translate,
} from "./topologyFormat";
import type { TopologyItem, TopologyLayer, TopologyStatusSlice, TopologyTone } from "./topologyTypes";

const STATUS_DEFS: { key: TopologyStatusSlice["key"]; label: MessageKey }[] = [
  { key: "status2xx", label: "realtime.hud.status2xx" },
  { key: "status3xx", label: "realtime.hud.status3xx" },
  { key: "status4xx", label: "realtime.hud.status4xx" },
  { key: "status5xx", label: "realtime.hud.status5xx" },
];

export function buildEntryItem(t: Translate, realtime: RealtimeMapState): TopologyItem {
  const connected = realtime.connection === "connected";
  const summary = realtime.summary;
  const fiveRatio = summary.totalQps > 0 ? (summary.status5xx ?? 0) / summary.totalQps : 0;
  const blockRatio = summary.totalQps > 0 ? summary.blockedQps / summary.totalQps : 0;
  const statusSlices: TopologyStatusSlice[] = connected
    ? STATUS_DEFS.map((def) => ({ key: def.key, label: t(def.label), value: summary[def.key] ?? 0 }))
    : [];
  const statusTotal = statusSlices.reduce((sum, slice) => sum + slice.value, 0);

  return {
    id: "entry",
    kind: "entry",
    title: t("overview.topology.entry"),
    subtitle: t("overview.topology.entryMeta"),
    tone: !connected ? "idle" : fiveRatio >= 0.2 || blockRatio >= 0.5 ? "danger" : fiveRatio >= 0.05 || blockRatio >= 0.2 ? "warn" : "ok",
    badge: connected ? `${formatQps(summary.totalQps)} req/s` : "—",
    path: "/observe/realtime",
    links: [
      { label: t("overview.topology.linkRealtime"), to: "/observe/realtime" },
      { label: t("overview.topology.linkRoutes"), to: "/gateway/routes" },
    ],
    details: [
      { label: t("realtime.summary.totalQps"), value: connected ? formatQps(summary.totalQps) : "—", mono: true },
      { label: t("realtime.summary.blockedQps"), value: connected ? formatQps(summary.blockedQps) : "—", mono: true },
      { label: t("realtime.hud.gatewayCount"), value: `${realtime.gateways.length}`, mono: true },
      { label: t("overview.topology.realtime"), value: t(`realtime.connection.${realtime.connection}` as MessageKey) },
    ],
    status: statusTotal > 0 ? statusSlices : undefined,
  };
}

export function buildGatewayItem(
  t: Translate,
  gateway: GatewayRegistryEntry,
  load: RealtimeGatewayLoad | undefined,
  connected: boolean,
): TopologyItem {
  const qps = connected ? load?.qps ?? 0 : null;
  const latency = gateway.healthLatencyMs == null ? "—" : `${Math.round(gateway.healthLatencyMs)} ms`;
  return {
    id: `gateway-${gateway.id}`,
    kind: "gateway",
    title: gateway.name,
    subtitle: gateway.hostNodeName ?? gateway.dataPlaneUrl ?? gateway.adminUrl,
    tone: healthTone(gateway.healthStatus),
    badge: qps == null
      ? (latency === "—" ? "—" : latency)
      : `${formatQps(qps)} req/s${latency === "—" ? "" : ` · ${latency}`}`,
    path: "/gateway/registry",
    links: [
      { label: t("overview.topology.linkGateway"), to: "/gateway/registry" },
      { label: t("overview.topology.linkRoutes"), to: "/gateway/routes" },
      { label: t("overview.topology.linkReleases"), to: "/gateway/releases" },
      { label: t("overview.topology.linkDrift"), to: "/gateway/drift" },
    ],
    details: [
      { label: t("gateway.environments.health"), value: text(t, GATEWAY_HEALTH, gateway.healthStatus, "gateway.environments.health.unknown") },
      { label: t("overview.topology.drift"), value: gateway.hasOpenDrift ? t("overview.topology.driftOpen") : t("overview.topology.driftClean") },
      { label: t("overview.topology.latency"), value: latency, mono: true },
      { label: t("realtime.summary.totalQps"), value: qps == null ? "—" : formatQps(qps), mono: true },
      { label: t("realtime.summary.blockedQps"), value: connected ? formatQps(load?.blockedQps ?? 0) : "—", mono: true },
      { label: t("overview.topology.kind"), value: t(`gateway.registry.kind.${gateway.kind}` as MessageKey) },
      { label: t("overview.topology.hostNode"), value: gateway.hostNodeName ?? "—" },
      { label: t("overview.topology.agents"), value: `${gateway.onlineAgentCount}/${gateway.agentCount}`, mono: true },
      { label: t("overview.topology.address"), value: gateway.dataPlaneUrl ?? gateway.adminUrl, mono: true },
    ],
  };
}

export function buildServerItem(
  t: Translate,
  server: Server,
  sample: ServerMetricSample | null,
  appCount: number,
): TopologyItem {
  const cpu = sample?.cpuUsedPercent ?? null;
  const online = isOnline(server);
  const memoryPercent = sample && sample.memoryTotalBytes > 0
    ? (sample.memoryUsedBytes / sample.memoryTotalBytes) * 100
    : null;
  const status = server.agent?.status ?? "unknown";

  return {
    id: `server-${server.id}`,
    kind: "server",
    title: server.name,
    subtitle: server.privateIp ?? server.displayAddress ?? server.hostname ?? "—",
    tone: online ? (server.maintenanceMode ? "warn" : "ok") : "danger",
    badge: !online
      ? text(t, SERVER_STATUS, status, "servers.status.unknown")
      : cpu == null ? t("overview.topology.noTelemetry") : `CPU ${percent(cpu)}`,
    load: online ? cpu : null,
    path: `/nodes/${server.id}`,
    details: [
      { label: t("overview.topology.status"), value: text(t, SERVER_STATUS, status, "servers.status.unknown") },
      { label: t("overview.topology.cpu"), value: percent(cpu), mono: true },
      {
        label: t("overview.topology.memory"),
        value: sample
          ? `${percent(memoryPercent)} · ${bytes(sample.memoryUsedBytes)} / ${bytes(sample.memoryTotalBytes)}`
          : "—",
        mono: true,
      },
      {
        label: t("overview.topology.network"),
        value: sample ? `↓ ${bytesRate(sample.netRxBytesSec)} ↑ ${bytesRate(sample.netTxBytesSec)}` : "—",
        mono: true,
      },
      { label: t("overview.topology.address"), value: server.privateIp ?? server.displayAddress ?? server.hostname ?? "—", mono: true },
      { label: t("overview.topology.appsOnNode"), value: `${appCount}`, mono: true },
    ],
  };
}

export function buildAppItem(t: Translate, app: AppDeploymentSummary): TopologyItem {
  const ports = app.ports.map((port) => `:${port.hostPort}→${port.containerPort}`).join("  ");
  return {
    id: `app-${app.id}`,
    kind: "app",
    title: app.name,
    subtitle: `${app.packageName} ${app.packageVersion}`,
    tone: appTone(app.status, app.health),
    badge: app.ports[0] ? `:${app.ports[0].hostPort}` : app.packageVersion,
    path: `/apps/deployments/${app.id}`,
    links: [{ label: t("overview.topology.linkApp"), to: `/apps/deployments/${app.id}` }],
    details: [
      { label: t("overview.topology.status"), value: text(t, APP_STATUS, app.status, "apps.health.unknown") },
      { label: t("apps.blueprint.health"), value: text(t, APP_HEALTH, app.health, "apps.health.unknown") },
      { label: t("overview.topology.hostNode"), value: app.nodeName },
      { label: t("overview.topology.ports"), value: ports || "—", mono: true },
    ],
  };
}

export function buildMoreItem(
  t: Translate,
  layer: TopologyLayer,
  count: number,
  badge: string,
  tone: TopologyTone,
): TopologyItem {
  return {
    id: `more-${layer}`,
    kind: "more",
    title: t("overview.topology.more", { count }),
    subtitle: t("overview.topology.moreHint"),
    tone,
    badge,
    path: "",
    details: [],
    links: [],
    expandLayer: layer,
  };
}

export function gatewayMoreItem(
  t: Translate,
  hidden: GatewayRegistryEntry[],
  loads: Map<string, RealtimeGatewayLoad>,
  connected: boolean,
): TopologyItem {
  const aggregateQps = hidden.reduce(
    (sum, gateway) => sum + (connected ? loads.get(gateway.id)?.qps ?? 0 : 0),
    0,
  );
  return buildMoreItem(
    t,
    "gateway",
    hidden.length,
    connected ? `${formatQps(aggregateQps)} req/s` : "—",
    hidden.some((gateway) => healthTone(gateway.healthStatus) !== "ok") ? "warn" : "idle",
  );
}

export function serverMoreItem(t: Translate, hidden: Server[]): TopologyItem {
  const online = hidden.filter((server) => isOnline(server)).length;
  return buildMoreItem(t, "server", hidden.length, `${online}/${hidden.length}`, online < hidden.length ? "warn" : "idle");
}

export function appMoreItem(t: Translate, hidden: AppDeploymentSummary[]): TopologyItem {
  const running = hidden.filter((app) => app.status === "running").length;
  return buildMoreItem(t, "app", hidden.length, `${running}/${hidden.length}`, running < hidden.length ? "warn" : "idle");
}

/** 与拓扑模型一致的节点排序：网关宿主 + 应用宿主，按名称稳定排列。 */
export function rankServerCandidates(
  gateways: GatewayRegistryEntry[],
  servers: Server[],
  apps: AppDeploymentSummary[],
  canServers: boolean,
): Server[] {
  if (!canServers) {
    return [];
  }

  const byId = new Map(servers.map((server) => [server.id, server]));
  const ids = new Set<string>();
  gateways.forEach((gateway) => {
    if (gateway.hostNodeId) ids.add(gateway.hostNodeId);
  });
  apps.forEach((app) => ids.add(app.nodeId));

  return [...ids]
    .map((id) => byId.get(id))
    .filter((server): server is Server => Boolean(server))
    .sort((left, right) => left.name.localeCompare(right.name));
}
