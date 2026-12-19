export type TrafficWindow = "15m" | "1h" | "6h" | "24h" | "7d";
export type TrafficGroupBy = "flow" | "port" | "protocol" | "src_ip" | "service";

export interface NetworkTrafficStatus {
  available: boolean;
  lastSampleAt: string | null;
  activeFlows: number;
  mode: string;
  error?: string | null;
}

export interface TrafficBreakdownItem {
  key: string;
  label: string;
  bytesPerSec: number;
  totalBytes: number;
  share: number;
  rps?: number | null;
  errorRate?: number | null;
}

export interface NetworkTrafficOverview {
  available: boolean;
  lastSampleAt: string | null;
  window: string;
  bytesInPerSec: number;
  bytesOutPerSec: number;
  totalBytesIn: number;
  totalBytesOut: number;
  activeFlows: number;
  l4Share: number;
  l7Share: number;
  l7Rps: number;
  l7ErrorRate: number;
  l7P95Ms: number;
  byProtocol: TrafficBreakdownItem[];
  byPort: TrafficBreakdownItem[];
  byService: TrafficBreakdownItem[];
  sourceMode?: "ebpf" | "agent" | string;
  scopeLabel?: string;
}

export interface NetworkTrafficSeriesPoint {
  timestamp: string;
  bytesInPerSec: number;
  bytesOutPerSec: number;
  l7Rps: number;
  l7ErrorRate: number;
  l7P95Ms: number;
}

export interface NetworkTrafficSeriesResponse {
  available: boolean;
  window: string;
  stepSeconds: number;
  points: NetworkTrafficSeriesPoint[];
  sourceMode?: "ebpf" | "agent" | string;
  scopeLabel?: string;
}

export interface NetworkTrafficFlowItem {
  key: string;
  srcIp: string | null;
  dstIp: string | null;
  dstPort: string | null;
  protocol: string;
  direction: string;
  serviceName: string | null;
  bytesPerSec: number;
  totalBytes: number;
  share: number;
  longLived: boolean;
  rps?: number | null;
}

export interface NetworkTrafficFlowsResponse {
  available: boolean;
  window: string;
  groupBy: string;
  items: NetworkTrafficFlowItem[];
}

export interface TrafficNodeScope {
  id: string;
  name: string;
  interfaces: string[];
}

export interface TrafficGatewayScope {
  id: string;
  name: string;
}

export interface NetworkTrafficScopesResponse {
  nodes: TrafficNodeScope[];
  gateways: TrafficGatewayScope[];
  ebpfInterfaces: string[];
  ebpfAvailable: boolean;
}
