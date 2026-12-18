import {
  Background,
  ReactFlow,
  type EdgeTypes,
  type NodeTypes,
  type ReactFlowInstance,
} from "@xyflow/react";
import "@xyflow/react/dist/style.css";
import { Maximize, ZoomIn, ZoomOut } from "lucide-react";
import { useCallback, useMemo, useRef, useState } from "react";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { TopologyEdgeView } from "./TopologyEdgeView";
import { TopologyInspector } from "./TopologyInspector";
import { TopologyNodeView } from "./TopologyNodeView";
import {
  buildTopology,
  CONTENT_PADDING,
  MAX_CANVAS_HEIGHT,
  MIN_CANVAS_HEIGHT,
  ROW_GAP,
  type BuildTopologyInput,
} from "./topologyModel";
import { filterTopologySource } from "./topologyFilter";
import { rankServerCandidates } from "./topologyItems";
import { TopologyToolbar } from "./TopologyToolbar";
import type { TopologyEdge, TopologyItem, TopologyLayer, TopologyNode } from "./topologyTypes";
import { useServerTelemetry, useTopologySource } from "./useTopologyData";
import "./OverviewTopology.css";

const PAGE_SIZE = 8;
const nodeTypes = { topology: TopologyNodeView } satisfies NodeTypes;
const edgeTypes = { topology: TopologyEdgeView } satisfies EdgeTypes;

export function OverviewTopology({ canGateway, canServers, canApps }: {
  canGateway: boolean;
  canServers: boolean;
  canApps: boolean;
}) {
  const { t } = useI18n();
  const source = useTopologySource(canGateway, canServers, canApps);
  const [visible, setVisible] = useState<Record<TopologyLayer, number>>({
    gateway: PAGE_SIZE,
    server: PAGE_SIZE,
    app: PAGE_SIZE,
  });
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [search, setSearch] = useState("");
  const [onlyIssues, setOnlyIssues] = useState(false);
  const flowRef = useRef<ReactFlowInstance<TopologyNode, TopologyEdge> | null>(null);

  const onExpand = useCallback((layer: TopologyLayer) => {
    setVisible((previous) => ({ ...previous, [layer]: previous[layer] + PAGE_SIZE }));
  }, []);
  const onActivate = useCallback((item: TopologyItem) => {
    setSelectedId((previous) => (previous === item.id ? null : item.id));
  }, []);
  const closeInspector = useCallback(() => setSelectedId(null), []);

  const filtered = useMemo(
    () => filterTopologySource({
      gateways: source.gateways,
      servers: source.servers,
      apps: source.apps,
      search,
      onlyIssues,
    }),
    [source.gateways, source.servers, source.apps, search, onlyIssues],
  );

  const candidates = useMemo(
    () => rankServerCandidates(filtered.gateways, filtered.servers, filtered.apps, canServers),
    [canServers, filtered.apps, filtered.gateways, filtered.servers],
  );
  const telemetryIds = useMemo(
    () => candidates.slice(0, visible.server).map((server) => server.id),
    [candidates, visible.server],
  );
  const telemetry = useServerTelemetry(canServers ? telemetryIds : []);

  const flow = useMemo(() => {
    const input: BuildTopologyInput = {
      t,
      gateways: filtered.gateways,
      servers: filtered.servers,
      apps: filtered.apps,
      realtime: source.realtime,
      telemetry,
      canServers,
      canApps,
      visible,
      selectedId,
      onActivate,
      onExpand,
    };
    return buildTopology(input);
  }, [
    t,
    filtered.gateways,
    filtered.servers,
    filtered.apps,
    source.realtime,
    telemetry,
    canServers,
    canApps,
    visible,
    selectedId,
    onActivate,
    onExpand,
  ]);

  const selected = useMemo(
    () => flow.nodes.find((node) => node.data.selected)?.data ?? null,
    [flow.nodes],
  );
  const contentHeight = Math.max(MIN_CANVAS_HEIGHT, flow.rows * ROW_GAP + CONTENT_PADDING);
  const viewportHeight = Math.min(MAX_CANVAS_HEIGHT, contentHeight);

  if (source.loading && flow.nodes.length === 0) {
    return (
      <div
        className="overview-topology overview-topology--pending"
        style={{ blockSize: MIN_CANVAS_HEIGHT }}
        role="status"
        aria-busy="true"
      >
        <span className="sr-only">{t("common.loading")}</span>
        <div className="overview-topology__skeleton" aria-hidden="true">
          <i /><i /><i /><i />
        </div>
      </div>
    );
  }

  if (flow.nodes.length === 0 && !filtered.active) {
    return source.error ? (
      <EmptyState
        title={t("common.loadFailed")}
        description={t("overview.topology.emptyHint")}
        illustration="gateway"
        action={<Button size="small" onClick={source.refetch}>{t("common.retry")}</Button>}
      />
    ) : (
      <EmptyState
        title={t("overview.topology.empty")}
        description={t("overview.topology.emptyHint")}
        illustration="gateway"
      />
    );
  }

  return (
    <div className="overview-topology" style={{ blockSize: viewportHeight }}>
      <TopologyToolbar
        search={search}
        onSearch={setSearch}
        onlyIssues={onlyIssues}
        onOnlyIssues={setOnlyIssues}
      />
      {flow.nodes.length === 0 ? (
        <div className="overview-topology--pending" style={{ blockSize: MIN_CANVAS_HEIGHT - 44 }}>
          <p className="f-field__hint">{t("overview.topology.noMatches")}</p>
        </div>
      ) : (
      <div className="overview-topology__scroll">
        <div className="overview-topology__canvas" style={{ blockSize: contentHeight }}>
          <ReactFlow
            key={`${visible.gateway}-${visible.server}-${visible.app}-${contentHeight}`}
            nodes={flow.nodes}
            edges={flow.edges}
            nodeTypes={nodeTypes}
            edgeTypes={edgeTypes}
            fitView
            fitViewOptions={{ padding: 0.08, maxZoom: 1 }}
            minZoom={0.35}
            maxZoom={1.2}
            nodesDraggable={false}
            nodesConnectable={false}
            elementsSelectable={false}
            nodesFocusable={false}
            edgesFocusable={false}
            zoomOnScroll={false}
            preventScrolling={false}
            proOptions={{ hideAttribution: true }}
            onInit={(instance) => { flowRef.current = instance; }}
            onPaneClick={closeInspector}
          >
            <Background gap={24} size={1} color="var(--c-border-subtle)" />
          </ReactFlow>
        </div>
      </div>
      )}
      <div className="overview-topology__zoom" role="group" aria-label={t("overview.topology.viewControls")}>
        <button
          type="button"
          aria-label={t("overview.topology.zoomIn")}
          title={t("overview.topology.zoomIn")}
          onClick={() => flowRef.current?.zoomIn({ duration: 160 })}
        >
          <ZoomIn size={14} aria-hidden="true" />
        </button>
        <button
          type="button"
          aria-label={t("overview.topology.zoomOut")}
          title={t("overview.topology.zoomOut")}
          onClick={() => flowRef.current?.zoomOut({ duration: 160 })}
        >
          <ZoomOut size={14} aria-hidden="true" />
        </button>
        <button
          type="button"
          aria-label={t("overview.topology.zoomFit")}
          title={t("overview.topology.zoomFit")}
          onClick={() => flowRef.current?.fitView({ padding: 0.08, maxZoom: 1, duration: 200 })}
        >
          <Maximize size={14} aria-hidden="true" />
        </button>
      </div>
      {selected ? (
        <TopologyInspector
          key={selected.id}
          item={selected}
          onClose={closeInspector}
        />
      ) : null}
    </div>
  );
}
