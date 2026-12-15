import { queryString, request } from "@/shared/api/http";
import type {
  Destination,
  GatewayApplication,
  GatewayRoute,
  PagedResponse,
  RouteCondition,
  RoutePath,
  TrafficSplit,
  UpstreamCluster,
} from "@/shared/api/types";
import type { PagedQuery } from "./registry";

export interface ApplicationPayload {
  name: string;
  description: string | null;
  resourceIdentifier: string | null;
  enabled: boolean;
}

export interface RouteConsumerBindingPayload {
  mode: string;
  consumerIds: string[] | null;
  consumerGroupId: string | null;
}

export interface RoutePayload {
  kind: string;
  applicationId: string;
  name: string;
  description: string | null;
  hosts: string[];
  paths: RoutePath[];
  vars: RouteCondition[];
  remoteAddrs: string[];
  methods: string[];
  methodScopes: Record<string, string[]> | null;
  priority: number;
  enableWebsocket: boolean;
  protection: string;
  upstreamClusterId: string;
  trafficSplit: TrafficSplit | null;
  consumerBinding: RouteConsumerBindingPayload | null;
  serverAddr: string | null;
  serverPort: number | null;
  remoteAddr: string | null;
  sni: string | null;
  snis: string[];
  tlsPassthrough: boolean;
  plugins: Record<string, unknown>;
  clearPluginSecrets?: string[];
  enabled: boolean;
}

export interface ClusterPayload {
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
  tlsCaCerts: string | null;
}

export interface DestinationPayload {
  host: string;
  port: number;
  weight: number;
  enabled: boolean;
}

export const applicationsApi = {
  list: (deploymentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<GatewayApplication>>(
      `/api/gateway/deployments/${deploymentId}/applications${queryString({ ...query })}`,
    ),
  get: (id: string) => request<GatewayApplication>(`/api/gateway/applications/${id}`),
  create: (deploymentId: string, payload: ApplicationPayload) =>
    request<GatewayApplication>(`/api/gateway/deployments/${deploymentId}/applications`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: ApplicationPayload & { version: string }) =>
    request<GatewayApplication>(`/api/gateway/applications/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  remove: (id: string) =>
    request<void>(`/api/gateway/applications/${id}`, { method: "DELETE" }),
};

export const routesApi = {
  list: (
    deploymentId: string,
    query: PagedQuery & { applicationId?: string; kind?: string } = {},
  ) =>
    request<PagedResponse<GatewayRoute>>(
      `/api/gateway/deployments/${deploymentId}/routes${queryString({ ...query })}`,
    ),
  get: (id: string) => request<GatewayRoute>(`/api/gateway/routes/${id}`),
  create: (deploymentId: string, payload: RoutePayload) =>
    request<GatewayRoute>(`/api/gateway/deployments/${deploymentId}/routes`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: RoutePayload & { version: string }) => {
    const { version, ...route } = payload;
    return request<GatewayRoute>(`/api/gateway/routes/${id}`, {
      method: "PUT",
      body: JSON.stringify({ route, version }),
    });
  },
  remove: (id: string) => request<void>(`/api/gateway/routes/${id}`, { method: "DELETE" }),
};

export const clustersApi = {
  list: (deploymentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<UpstreamCluster>>(
      `/api/gateway/deployments/${deploymentId}/clusters${queryString({ ...query })}`,
    ),
  get: (id: string) => request<UpstreamCluster>(`/api/gateway/clusters/${id}`),
  create: (deploymentId: string, payload: ClusterPayload) =>
    request<UpstreamCluster>(`/api/gateway/deployments/${deploymentId}/clusters`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: ClusterPayload & { version: string }) => {
    const { version, ...cluster } = payload;
    return request<UpstreamCluster>(`/api/gateway/clusters/${id}`, {
      method: "PUT",
      body: JSON.stringify({ cluster, version }),
    });
  },
  remove: (id: string) => request<void>(`/api/gateway/clusters/${id}`, { method: "DELETE" }),
  destinations: (id: string) =>
    request<Destination[]>(`/api/gateway/clusters/${id}/destinations`),
  createDestination: (id: string, payload: DestinationPayload) =>
    request<Destination>(`/api/gateway/clusters/${id}/destinations`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  updateDestination: (id: string, payload: DestinationPayload & { version: string }) =>
    request<Destination>(`/api/gateway/destinations/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  removeDestination: (id: string) =>
    request<void>(`/api/gateway/destinations/${id}`, { method: "DELETE" }),
};
