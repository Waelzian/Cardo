import { queryString, request } from "./http";
import type {
  Changeset,
  CloneResult,
  DeploymentDetail,
  DeploymentProbe,
  DeploymentSummary,
  DriftReport,
  GatewayApplication,
  GatewayEnvironment,
  GatewayRoute,
  PagedResponse,
  PluginCatalog,
  PrecheckResult,
  ReconcileRun,
  ReleaseDetail,
  ReleaseSummary,
  UpstreamCluster,
  Destination,
  CredentialSummary,
  GatewayResourceOption,
} from "./types";

export interface PagedQuery {
  page?: number;
  pageSize?: number;
  search?: string;
}

export interface EnvironmentPayload {
  name: string;
  description: string | null;
  sortOrder: number;
}

export interface DeploymentPayload {
  name: string;
  adminUrl: string;
  sortOrder: number;
}

export interface DeploymentCreatePayload extends DeploymentPayload {
  adminKey: string;
  viewerKey: string;
}

export interface ApplicationPayload {
  name: string;
  description: string | null;
  resourceIdentifier: string | null;
  enabled: boolean;
}

export interface RoutePayload {
  applicationId: string;
  name: string;
  description: string | null;
  hosts: string[];
  path: string;
  pathType: string;
  methods: string[];
  priority: number;
  protection: string;
  requiredScopes: string[];
  upstreamClusterId: string;
  plugins: Record<string, unknown>;
  enabled: boolean;
}

export interface ClusterPayload {
  name: string;
  description: string | null;
  scheme: string;
  lbType: string;
  passHost: string;
  upstreamHost: string | null;
  connectTimeout: number;
  sendTimeout: number;
  readTimeout: number;
  retries: number;
  healthCheckEnabled: boolean;
  healthCheckPath: string;
  healthCheckInterval: number;
  healthCheckTimeout: number;
  healthCheckHealthy: number;
  healthCheckUnhealthy: number;
}

export interface DestinationPayload {
  host: string;
  port: number;
  weight: number;
  enabled: boolean;
}

export const environmentsApi = {
  list: (query: PagedQuery = {}) =>
    request<PagedResponse<GatewayEnvironment>>(
      `/api/gateway/environments${queryString({ ...query })}`,
    ),
  get: (id: string) => request<GatewayEnvironment>(`/api/gateway/environments/${id}`),
  create: (payload: EnvironmentPayload) =>
    request<GatewayEnvironment>("/api/gateway/environments", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: EnvironmentPayload & { version: string }) =>
    request<GatewayEnvironment>(`/api/gateway/environments/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  remove: (id: string) =>
    request<void>(`/api/gateway/environments/${id}`, { method: "DELETE" }),
};

export const deploymentsApi = {
  list: (environmentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<DeploymentSummary>>(
      `/api/gateway/environments/${environmentId}/deployments${queryString({ ...query })}`,
    ),
  get: (id: string) => request<DeploymentDetail>(`/api/gateway/deployments/${id}`),
  create: (environmentId: string, payload: DeploymentCreatePayload) =>
    request<DeploymentSummary>(`/api/gateway/environments/${environmentId}/deployments`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: DeploymentPayload & { version: string }) =>
    request<DeploymentSummary>(`/api/gateway/deployments/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  remove: (id: string) =>
    request<void>(`/api/gateway/deployments/${id}`, { method: "DELETE" }),
  credentials: (id: string, payload: { adminKey: string; viewerKey: string }) =>
    request<CredentialSummary>(`/api/gateway/deployments/${id}/credentials`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  probe: (id: string) =>
    request<DeploymentProbe>(`/api/gateway/deployments/${id}/probe`, { method: "POST" }),
  clone: (id: string, targetDeploymentId: string) =>
    request<CloneResult>(`/api/gateway/deployments/${id}/clone`, {
      method: "POST",
      body: JSON.stringify({ targetDeploymentId }),
    }),
};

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
  list: (deploymentId: string, query: PagedQuery & { applicationId?: string } = {}) =>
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

export const changesetsApi = {
  get: (deploymentId: string) =>
    request<Changeset>(`/api/gateway/deployments/${deploymentId}/changeset`),
};

export const releasesApi = {
  list: (deploymentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<ReleaseSummary>>(
      `/api/gateway/deployments/${deploymentId}/releases${queryString({ ...query })}`,
    ),
  get: (deploymentId: string, releaseId: string) =>
    request<ReleaseDetail>(`/api/gateway/deployments/${deploymentId}/releases/${releaseId}`),
  precheck: (deploymentId: string) =>
    request<PrecheckResult>(`/api/gateway/deployments/${deploymentId}/releases/precheck`, {
      method: "POST",
    }),
  create: (deploymentId: string, note: string | null) =>
    request<ReleaseSummary>(`/api/gateway/deployments/${deploymentId}/releases`, {
      method: "POST",
      body: JSON.stringify({ note }),
    }),
  rollback: (deploymentId: string, releaseId: string, note: string | null) =>
    request<ReleaseSummary>(
      `/api/gateway/deployments/${deploymentId}/releases/${releaseId}/rollback`,
      { method: "POST", body: JSON.stringify({ note }) },
    ),
};

export const driftApi = {
  list: (deploymentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<DriftReport>>(
      `/api/gateway/deployments/${deploymentId}/drift${queryString({ ...query })}`,
    ),
  get: (deploymentId: string, reportId: string) =>
    request<DriftReport>(`/api/gateway/deployments/${deploymentId}/drift/${reportId}`),
  reconcile: (deploymentId: string) =>
    request<ReconcileRun>(`/api/gateway/deployments/${deploymentId}/reconcile`, {
      method: "POST",
    }),
  runs: (deploymentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<ReconcileRun>>(
      `/api/gateway/deployments/${deploymentId}/reconcile-runs${queryString({ ...query })}`,
    ),
};

export const pluginCatalogApi = {
  get: () => request<PluginCatalog>("/api/gateway/plugin-catalog"),
};

export const gatewayResourcesApi = {
  list: () => request<GatewayResourceOption[]>("/api/gateway/resources"),
};
