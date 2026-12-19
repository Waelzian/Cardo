import { MarkerType } from "@xyflow/react";
import type {
  AppDeploymentSummary,
  GatewayRegistryEntry,
  RealtimeGatewayLoad,
  Server,
  ServerMetricSample,
} from "@/shared/api/types";
import { isOnline } from "../servers/serverFormat";
import type { RealtimeMapState } from "../realtime/useRealtimeMapStream";
import { appTone, formatQps, healthTone, type Translate } from "./topologyFormat";
import {
  appMoreItem,
  buildAppItem,
  buildEntryItem,
  buildGatewayItem,
  buildServerItem,
  gatewayMoreItem,
  rankServerCandidates,
  serverMoreItem,
} from "./topologyItems";
import type {
  TopologyEdge,
  TopologyFlow,
  TopologyItem,
  TopologyLayer,
  TopologyNode,
  TopologyTone,
} from "./topologyTypes";

export const COLUMN_GAP = 300;
/** 行距略大于节点实际高度（约 90px），保证名称与徽标不重叠。 */
export const ROW_GAP = 96;
export const MIN_CANVAS_HEIGHT = 420;
export const MAX_CANVAS_HEIGHT = 920;
export const CONTENT_PADDING = 56;

export type BuildTopologyInput = {
  t: Translate;
  gateways: GatewayRegistryEntry[];
  servers: Server[];
  apps: AppDeploymentSummary[];
  realtime: RealtimeMapState;
  telemetry: Map<string, ServerMetricSample | null>;
  canServers: boolean;
  canApps: boolean;
  visible: Record<TopologyLayer, number>;
  selectedId: string | null;
  selectedEdgeId: string | null;
  onActivate: (item: TopologyItem) => void;
  onOpen: (item: TopologyItem) => void;
  onExpand: (layer: TopologyLayer) => void;
};

const EDGE_STROKE: Record<TopologyTone, string> = {
  ok: "var(--c-ok-dot)",
  warn: "var(--c-warn-dot)",
  danger: "var(--c-err-dot)",
  idle: "var(--c-border-strong)",
};

function sliceLayer<T>(items: T[], limit: number): { shown: T[]; hidden: T[] } {
  return items.length <= limit
    ? { shown: items, hidden: [] }
    : { shown: items.slice(0, limit), hidden: items.slice(limit) };
}

function makeEdge(
  source: string,
  target: string,
  tone: TopologyTone,
  width: number,
  active: boolean,
  relationKey: string,
  label?: string,
  channel?: string,
  dashed = false,
): TopologyEdge {
  const color = EDGE_STROKE[tone];
  return {
    id: `e-${source}-${target}`,
    source,
    target,
    type: "topology",
    selectable: true,
    focusable: true,
    interactionWidth: 18,
    data: { tone, width, active, relationKey, label, channel, dashed },
    markerEnd: { type: MarkerType.ArrowClosed, width: 9, height: 9, color },
  };
}

export function buildTopology(input: BuildTopologyInput): TopologyFlow {
  const {
    t,
    gateways,
    servers,
    apps,
    realtime,
    telemetry,
    canServers,
    canApps,
    visible,
    selectedId,
    selectedEdgeId,
    onActivate,
    onOpen,
  } = input;

  const connected = realtime.connection === "connected";
  const loads = new Map<string, RealtimeGatewayLoad>(
    realtime.gateways.map((item) => [item.gatewayId, item]),
  );

  const sortedGateways = [...gateways].sort((left, right) => {
    const leftQps = connected ? loads.get(left.id)?.qps ?? -1 : -1;
    const rightQps = connected ? loads.get(right.id)?.qps ?? -1 : -1;
    return rightQps - leftQps || left.name.localeCompare(right.name);
  });
  const gatewaySlice = sliceLayer(sortedGateways, visible.gateway);

  const serverList = rankServerCandidates(gateways, servers, apps, canServers);
  const serverSlice = sliceLayer(serverList, visible.server);
  const visibleServerIds = new Set(serverSlice.shown.map((item) => item.id));

  const appList = canApps && canServers
    ? apps
        .filter((app) => visibleServerIds.has(app.nodeId))
        .sort((left, right) => left.name.localeCompare(right.name))
    : [];
  const appSlice = sliceLayer(appList, visible.app);

  const appCountByNode = new Map<string, number>();
  apps.forEach((app) => appCountByNode.set(app.nodeId, (appCountByNode.get(app.nodeId) ?? 0) + 1));

  const entryItem = buildEntryItem(t, realtime);
  const gatewayItems = gatewaySlice.shown.map((gateway) =>
    buildGatewayItem(t, gateway, loads.get(gateway.id), connected));
  const gatewayMore = gatewaySlice.hidden.length > 0
    ? gatewayMoreItem(t, gatewaySlice.hidden, loads, connected)
    : null;

  const serverItems = serverSlice.shown.map((server) =>
    buildServerItem(t, server, telemetry.get(server.id) ?? null, appCountByNode.get(server.id) ?? 0));
  const serverMore = serverSlice.hidden.length > 0 ? serverMoreItem(t, serverSlice.hidden) : null;

  const appItems = appSlice.shown.map((app) => buildAppItem(t, app));
  const appMore = appSlice.hidden.length > 0 ? appMoreItem(t, appSlice.hidden) : null;

  const columns: TopologyItem[][] = [];
  if (gatewayItems.length > 0) columns.push([entryItem]);
  if (gatewayItems.length > 0) columns.push(gatewayMore ? [...gatewayItems, gatewayMore] : gatewayItems);
  if (serverItems.length > 0) columns.push(serverMore ? [...serverItems, serverMore] : serverItems);
  if (appItems.length > 0) columns.push(appMore ? [...appItems, appMore] : appItems);

  const rowCount = Math.max(1, ...columns.map((column) => column.length));
  const nodes: TopologyNode[] = [];
  columns.forEach((column, columnIndex) => {
    const startY = 28 + ((rowCount - column.length) * ROW_GAP) / 2;
    column.forEach((item, rowIndex) => {
      nodes.push({
        id: item.id,
        type: "topology",
        position: { x: columnIndex * COLUMN_GAP, y: startY + rowIndex * ROW_GAP },
        draggable: false,
        selectable: false,
        data: {
          ...item,
          selected: item.id === selectedId,
          onActivate: () => (item.expandLayer ? input.onExpand(item.expandLayer) : onActivate(item)),
          onOpen: () => onOpen(item),
        },
      });
    });
  });

  const edges: TopologyEdge[] = [];
  const serverById = new Map(servers.map((item) => [item.id, item]));
  const serverNodeIds = new Set(serverItems.map((item) => item.id));
  const appNodeIds = new Set(appItems.map((item) => item.id));

  gatewaySlice.shown.forEach((gateway) => {
    const load = loads.get(gateway.id);
    const qps = connected ? load?.qps ?? 0 : 0;
    const blockedRatio = qps > 0 ? (load?.blockedQps ?? 0) / qps : 0;
    const tone: TopologyTone = healthTone(gateway.healthStatus) === "danger"
      ? "danger"
      : blockedRatio >= 0.25
        ? "warn"
        : "ok";
    const width = qps <= 0 ? 1.4 : Math.min(4, 1.5 + Math.log10(qps + 1) * 0.9);
    const target = `gateway-${gateway.id}`;
    edges.push(makeEdge(
      "entry",
      target,
      tone,
      width,
      connected && qps > 0,
      "ingressGateway",
      connected && qps > 0 ? `${formatQps(qps)} req/s` : undefined,
    ));

    const serverNode = gateway.hostNodeId ? `server-${gateway.hostNodeId}` : "";
    if (serverNode && serverNodeIds.has(serverNode)) {
      const server = serverById.get(gateway.hostNodeId ?? "");
      const serverTone: TopologyTone = healthTone(gateway.healthStatus) === "danger"
        ? "danger"
        : server && !isOnline(server) ? "danger" : "idle";
      const channelLabel = server?.tunnelIp
        ? "Tunnel"
        : server?.privateIp
          ? "LAN"
          : server?.publicIp
            ? "Public"
            : undefined;
      edges.push(makeEdge(target, serverNode, serverTone, 1.4, false, "gatewayHost", channelLabel, channelLabel));
    }

    const sourceAppNode = gateway.sourceAppDeploymentId ? `app-${gateway.sourceAppDeploymentId}` : "";
    if (sourceAppNode && appNodeIds.has(sourceAppNode)) {
      edges.push(makeEdge(sourceAppNode, target, "idle", 1.2, false, "sourceApp", undefined, undefined, true));
    }
  });

  const hiddenQps = gatewaySlice.hidden.reduce(
    (sum, gateway) => sum + (connected ? loads.get(gateway.id)?.qps ?? 0 : 0),
    0,
  );
  if (gatewayMore && connected && hiddenQps > 0) {
    const moreTone: TopologyTone = gatewayMore.tone === "warn" ? "warn" : "idle";
    const moreWidth = Math.min(3.2, 1.4 + Math.log10(hiddenQps + 1) * 0.8);
    edges.push(makeEdge("entry", gatewayMore.id, moreTone, moreWidth, false, "more", `${formatQps(hiddenQps)} req/s`));
  }

  appSlice.shown.forEach((app) => {
    const serverNode = `server-${app.nodeId}`;
    if (!appNodeIds.has(`app-${app.id}`) || !serverNodeIds.has(serverNode)) return;
    edges.push(makeEdge(serverNode, `app-${app.id}`, appTone(app.status, app.health), 1.4, false, "hostApp"));
  });

  for (const edge of edges) {
    if (edge.data) {
      edge.data.selected = edge.id === selectedEdgeId;
    }
  }

  return { nodes, edges, rows: rowCount };
}
