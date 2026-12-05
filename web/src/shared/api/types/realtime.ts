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
  dstEnvironmentId: string | null;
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
}

export interface RealtimeTrafficFrame {
  timestamp: number;
  serverTime: string;
  sampled: boolean;
  degraded: boolean;
  summary: RealtimeTrafficSummary;
  arcs: RealtimeTrafficArc[];
}
