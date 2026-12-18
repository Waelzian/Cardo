export interface GeoIpStatus {
  available: boolean;
  geoLite2Loaded: boolean;
  ip2RegionLoaded: boolean;
  geoLite2Path: string | null;
  ip2RegionPath: string | null;
  error: string | null;
  loadedAt: string | null;
  cacheEntries: number;
  provider: string | null;
}

export interface RealtimeMapStatus {
  enabled: boolean;
  subscribers: number;
  ticks: number;
  lastTickAt: string | null;
  lastError: string | null;
  table: string;
  gateways: number;
  geo: GeoIpStatus;
}

export interface RealtimeTrafficArc {
  srcIp: string;
  srcLabel: string;
  srcCoords: [number, number];
  srcCountry: string;
  srcIsCn: boolean;
  srcIsPrivate: boolean;
  dstGatewayId: string | null;
  dstLabel: string;
  dstCoords: [number, number];
  isAttack: boolean;
  rejectReason: string | null;
  samplePath: string | null;
  count: number;
}

export interface RealtimeTrafficSummary {
  totalQps: number;
  blockedQps: number;
  arcs: number;
  unresolved: number;
  /** Phase 4A 起提供；旧帧或降级帧可能缺失。 */
  status2xx?: number;
  status3xx?: number;
  status4xx?: number;
  status5xx?: number;
  /** eBPF 流量旁路指标；未部署或无数据时为 0。 */
  bytesInPerSec?: number;
  bytesOutPerSec?: number;
  activeFlowCount?: number;
}

export interface RealtimeTopRoute {
  path: string;
  routeId: string | null;
  gatewayId: string | null;
  gatewayLabel: string;
  qps: number;
  blockedQps: number;
}

export interface RealtimeTopIp {
  ip: string;
  label: string;
  country: string;
  isCn: boolean;
  isPrivate: boolean;
  qps: number;
  blockedQps: number;
  isAttack: boolean;
}

export interface RealtimeGatewayLoad {
  gatewayId: string;
  label: string;
  coords: [number, number];
  qps: number;
  blockedQps: number;
}

export interface RealtimeTrafficFrame {
  timestamp: number;
  serverTime: string;
  sampled: boolean;
  degraded: boolean;
  summary: RealtimeTrafficSummary;
  arcs: RealtimeTrafficArc[];
  topRoutes?: RealtimeTopRoute[];
  topIps?: RealtimeTopIp[];
  gateways?: RealtimeGatewayLoad[];
}
