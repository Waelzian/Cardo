import type { Destination } from "./core";

export interface UpstreamCluster {
  id: string;
  deploymentId: string;
  name: string;
  description: string | null;
  scheme: string;
  lbType: string;
  hashOn: string | null;
  hashKey: string | null;
  passHost: string;
  upstreamHost: string | null;
  connectTimeout: number;
  sendTimeout: number;
  readTimeout: number;
  retries: number;
  retryTimeout: number | null;
  healthCheckEnabled: boolean;
  healthCheckType: string;
  healthCheckPath: string;
  healthCheckInterval: number;
  healthCheckTimeout: number;
  healthCheckHealthy: number;
  healthCheckUnhealthy: number;
  passiveHealthCheckEnabled: boolean;
  passiveHealthyHttpStatuses: number[];
  passiveUnhealthyHttpStatuses: number[];
  passiveHealthySuccesses: number;
  passiveUnhealthyHttpFailures: number;
  passiveUnhealthyTcpFailures: number;
  passiveUnhealthyTimeouts: number;
  keepalivePoolSize: number;
  keepalivePoolIdleTimeout: number;
  keepalivePoolRequests: number;
  warmUpEnabled: boolean;
  warmUpSeconds: number;
  warmUpMinWeightPercent: number;
  tlsVerify: boolean | null;
  tlsClientCertBindingId: string | null;
  tlsClientCertName: string | null;
  hasTlsCaCerts: boolean;
  routeCount: number;
  destinations: Destination[];
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface RoutePath {
  value: string;
  type: string;
}

export interface RouteCondition {
  subject: string;
  operator: string;
  values: string[];
}

export interface TrafficSplitTarget {
  clusterId: string;
  weight: number;
}

export interface TrafficSplitRule {
  conditions: RouteCondition[];
  targets: TrafficSplitTarget[];
}

export interface TrafficSplit {
  rules: TrafficSplitRule[];
}

export interface RouteConsumerBinding {
  consumerIds: string[];
  consumerGroupId: string | null;
  consumerNames: string[];
  consumerGroupName: string | null;
}

export interface GatewayRoute {
  id: string;
  deploymentId: string;
  applicationId: string;
  applicationName: string;
  kind: string;
  name: string;
  description: string | null;
  hosts: string[];
  paths: RoutePath[];
  vars: RouteCondition[];
  remoteAddrs: string[];
  methods: string[];
  methodScopes: Record<string, string[]>;
  priority: number;
  enableWebsocket: boolean;
  protection: string;
  upstreamClusterId: string | null;
  upstreamClusterName: string;
  trafficSplit: TrafficSplit;
  consumerBinding: RouteConsumerBinding | null;
  serverAddr: string | null;
  serverPort: number | null;
  remoteAddr: string | null;
  sni: string | null;
  snis: string[];
  tlsPassthrough: boolean;
  plugins: Record<string, unknown>;
  enabled: boolean;
  warnings: string[];
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface ChangesetFieldChange {
  path: string;
  change: string;
  before: unknown;
  after: unknown;
}

export interface ChangesetItem {
  kind: string;
  id: string;
  name: string;
  change: string;
  changes?: ChangesetFieldChange[];
  before?: unknown;
  after?: unknown;
}

export interface CompileIssue {
  code: string;
  message: string;
  kind: string | null;
  resourceId: string | null;
  resourceName: string | null;
}

export interface Changeset {
  deploymentId: string;
  baseReleaseId: string | null;
  baseVersion: number | null;
  changeCount: number;
  upstreamCount: number;
  routeCount: number;
  policyCount: number;
  items: ChangesetItem[];
  blocking: CompileIssue[];
  warnings: string[];
}
