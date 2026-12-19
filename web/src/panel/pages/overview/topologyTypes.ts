import type { Edge, Node } from "@xyflow/react";

export type TopologyKind = "entry" | "gateway" | "server" | "app" | "more";
export type TopologyTone = "ok" | "warn" | "danger" | "idle";
export type TopologyLayer = "gateway" | "server" | "app";

export type TopologyDetail = {
  label: string;
  value: string;
  mono?: boolean;
};

export type TopologyLink = {
  label: string;
  to: string;
};

export type TopologyStatusSlice = {
  key: "status2xx" | "status3xx" | "status4xx" | "status5xx";
  label: string;
  value: number;
};

export type TopologyItem = {
  id: string;
  kind: TopologyKind;
  title: string;
  subtitle: string;
  tone: TopologyTone;
  /** 节点下方的一行等宽关键数值，例如 `124 req/s · 8ms`。 */
  badge: string;
  /** 0–100，仅节点层用于绘制负载环。 */
  load?: number | null;
  path: string;
  details: TopologyDetail[];
  links?: TopologyLink[];
  /** 入口节点的全局状态码分布（真实 SSE 汇总）。 */
  status?: TopologyStatusSlice[];
  /** 「+N 更多」聚合节点点击后展开的层。 */
  expandLayer?: TopologyLayer;
};

export type TopologyNodeData = TopologyItem & {
  selected: boolean;
  onActivate: () => void;
  onOpen: () => void;
};

export type TopologyNode = Node<TopologyNodeData>;

export type TopologyEdgeData = {
  tone: TopologyTone;
  width: number;
  active: boolean;
  label?: string;
  relationKey: string;
  channel?: string;
  selected?: boolean;
  dashed?: boolean;
};

export type TopologyEdge = Edge<TopologyEdgeData>;

export type TopologyFlow = {
  nodes: TopologyNode[];
  edges: TopologyEdge[];
  rows: number;
};
