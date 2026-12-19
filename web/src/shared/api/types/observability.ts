export type SecurityAuditSource = "operations" | "identity" | "gateway";
export type SecurityAuditCoverage = "complete" | "sampled" | "aggregate";

export interface SecurityAuditActor {
  type: string;
  id: string | null;
  name: string | null;
}

export interface SecurityAuditTarget {
  type: string | null;
  id: string | null;
}

export interface SecurityAuditEvent {
  id: string;
  occurredAt: string;
  source: string;
  category: string;
  actor: SecurityAuditActor;
  action: string;
  target: SecurityAuditTarget;
  result: string;
  correlationId: string | null;
  coverage: string;
  details: Record<string, unknown> | null;
}

export interface SecurityAuditPage {
  source: string;
  schemaVersion: number;
  items: SecurityAuditEvent[];
  nextCursor: string | null;
  hasMore: boolean;
  coverage: string;
  retentionDays: number;
  warnings: string[];
}

export interface SecurityAuditSourceStatus {
  source: string;
  available: boolean;
  coverage: string;
  retentionDays: number;
  error: string | null;
}

export interface SecurityAuditSourcesResponse {
  items: SecurityAuditSourceStatus[];
}

export interface PlatformAlert {
  id: string;
  kind: string;
  subjectType: string;
  subjectId: string;
  subjectName: string | null;
  severity: string;
  state: string;
  summary: string;
  detail: Record<string, unknown> | null;
  startedAt: string;
  lastSeenAt: string;
  resolvedAt: string | null;
  notifiedAt: string | null;
}

export interface PlatformAlertPage {
  items: PlatformAlert[];
  total: number;
  openCritical: number;
  openWarning: number;
}

export interface GatewayObservabilityItem {
  deploymentId: string;
  name: string;
  kind: string;
  healthStatus: string;
  lastHealthAt: string | null;
  metricsRead: boolean;
  logRead: boolean;
  requests: number;
  denied: number;
  denyRate: number;
  redisUnavailable: number;
  idpUnavailable: number;
  refreshFail: number;
  breakerOpen: number;
  openAlerts: number;
}

export interface GatewaySeriesPoint {
  bucketAt: string;
  requests: number;
  allowed: number;
  denied: number;
  redisUnavailable: number;
  idpUnavailable: number;
  refreshFail: number;
  breakerOpen: number;
}

export interface GatewaySeriesResponse {
  deploymentId: string;
  items: GatewaySeriesPoint[];
}

export interface ObservabilityCounts {
  gateways: number;
  gatewaysHealthy: number;
  gatewaysMetricsRead: number;
  openCritical: number;
  openWarning: number;
  certificatesAttention: number;
  agentsOffline: number;
}

export interface ObservabilityOverview {
  counts: ObservabilityCounts;
  gateways: GatewayObservabilityItem[];
  recentAlerts: PlatformAlert[];
}

export interface GatewayInstanceRef {
  id: string;
  name: string;
}

export interface GatewayAuthReasonItem {
  reason: string;
  count: number;
}

export interface GatewayRouteMetricItem {
  route: string;
  service: string;
  qps: number;
  errorRate: number;
  p95Ms: number;
}

export interface GatewayDetailedPoint {
  timestamp: string;
  qps: number;
  status2xx: number;
  status3xx: number;
  status4xx: number;
  status5xx: number;
  p50Ms: number;
  p95Ms: number;
  p99Ms: number;
  ingressBps: number;
  egressBps: number;
  authRequests: number;
  authDenied: number;
}

export interface GatewayDetailedMetricsResponse {
  deploymentId: string;
  window: string;
  stepSeconds: number;
  vmAvailable: boolean;
  qps: number;
  totalRequests: number;
  status2xx: number;
  status3xx: number;
  status4xx: number;
  status5xx: number;
  errorRate: number;
  p50Ms: number;
  p95Ms: number;
  p99Ms: number;
  ingressBps: number;
  egressBps: number;
  activeConnections: number;
  instances: GatewayInstanceRef[];
  points: GatewayDetailedPoint[];
  topRoutes: GatewayRouteMetricItem[];
  authReasons: GatewayAuthReasonItem[];
}

export interface GatewayLiveRoutePoint {
  route: string;
  qps: number;
  errorRate: number;
}

export interface GatewayLiveFrame {
  timestamp: string;
  qps: number;
  status2xx: number;
  status3xx: number;
  status4xx: number;
  status5xx: number;
  p95Ms: number;
  ingressBps: number;
  egressBps: number;
  activeConnections: number;
  authDenied: number;
  topRoutes: GatewayLiveRoutePoint[];
  degraded: boolean;
}

export interface LogHistogramBucket {
  timestamp: string;
  count: number;
}

export interface LogHistogramResponse {
  stepSeconds: number;
  buckets: LogHistogramBucket[];
}
