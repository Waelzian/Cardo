import {
  Background,
  MiniMap,
  ReactFlow,
  type EdgeTypes,
  type NodeTypes,
  type ReactFlowInstance,
} from "@xyflow/react";
import "@xyflow/react/dist/style.css";
import { useCallback, useMemo, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { TopologyEdgeInspector } from "./TopologyEdgeInspector";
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
import { TopologyZoomControls } from "./TopologyZoomControls";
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
  const navigate = useNavigate();
  const source = useTopologySource(canGateway, canServers, canApps);
  const [visible, setVisible] = useState<Record<TopologyLayer, number>>({
    gateway: PAGE_SIZE,
    server: PAGE_SIZE,
    app: PAGE_SIZE,
  });
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [selectedEdgeId, setSelectedEdgeId] = useState<string | null>(null);
  const [search, setSearch] = useState("");
  const [onlyIssues, setOnlyIssues] = useState(false);
  const flowRef = useRef<ReactFlowInstance<TopologyNode, TopologyEdge> | null>(null);

  const onExpand = useCallback((layer: TopologyLayer) => {
    setVisible((previous) => ({ ...previous, [layer]: previous[layer] + PAGE_SIZE }));
  }, []);
  const onActivate = useCallback((item: TopologyItem) => {
    setSelectedId((previous) => (previous === item.id ? null : item.id));
    setSelectedEdgeId(null);
  }, []);
  const onOpen = useCallback((item: TopologyItem) => {
    if (item.path) navigate(item.path);
  }, [navigate]);
  const onEdgeSelect = useCallback((edge: TopologyEdge) => {
    setSelectedEdgeId((previous) => (previous === edge.id ? null : edge.id));
    setSelectedId(null);
  }, []);
  const closeInspector = useCallback(() => {
    setSelectedId(null);
    setSelectedEdgeId(null);
  }, []);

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
      selectedEdgeId,
      onActivate,
      onOpen,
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
    selectedEdgeId,
    onActivate,
    onOpen,
    onExpand,
  ]);

  const selected = useMemo(
    () => flow.nodes.find((node) => node.data.selected)?.data ?? null,
    [flow.nodes],
  );
  const selectedEdge = useMemo(
    () => flow.edges.find((edge) => edge.data?.selected) ?? null,
    [flow.edges],
  );
  const edgeTitles = useMemo(() => {
    if (!selectedEdge) return { source: "", target: "" };
    const find = (id: string) => flow.nodes.find((node) => node.id === id)?.data.title ?? id;
    return { source: find(selectedEdge.source), target: find(selectedEdge.target) };
  }, [flow.nodes, selectedEdge]);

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
        <div className="overview-topology__skeleton" aria-hidden="true"><i /><i /><i /><i /></div>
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
              fitViewOptions={{ padding: 0.1, maxZoom: 1 }}
              minZoom={0.3}
              maxZoom={1.5}
              nodesDraggable={false}
              nodesConnectable={false}
              elementsSelectable
              nodesFocusable={false}
              edgesFocusable
              zoomOnDoubleClick={false}
              onInit={(instance) => { flowRef.current = instance; }}
              onEdgeClick={(_, edge) => onEdgeSelect(edge)}
              onPaneClick={closeInspector}
              proOptions={{ hideAttribution: true }}
            >
              <Background gap={24} size={1} color="var(--c-border-subtle)" />
              <MiniMap
                pannable
                zoomable
                position="bottom-left"
                className="overview-topology__minimap"
                nodeStrokeWidth={2}
              />
            </ReactFlow>
          </div>
        </div>
      )}
      <TopologyZoomControls flowRef={flowRef} />
      {selected ? (
        <TopologyInspector
          key={selected.id}
          item={selected}
          onClose={closeInspector}
        />
      ) : selectedEdge ? (
        <TopologyEdgeInspector
          key={selectedEdge.id}
          edge={selectedEdge}
          sourceTitle={edgeTitles.source}
          targetTitle={edgeTitles.target}
          onClose={closeInspector}
        />
      ) : null}
    </div>
  );
}
