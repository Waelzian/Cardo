import { queryString, request } from "./http";
import type {
  Changeset,
  CloneResult,
  ConsumerCredential,
  CreatedConsumerCredential,
  DeploymentDetail,
  DeploymentPluginCatalog,
  DeploymentProbe,
  DeploymentSummary,
  Destination,
  DriftReport,
  GatewayApplication,
  GatewayCertificate,
  GatewayConsumer,
  GatewayConsumerGroup,
  GatewayEnvironment,
  GatewayRoute,
  CertificateIssuer,
  CertificateIssuerTestResult,
  CertificateSummary,
  CertificateUsage,
  GlobalPlugins,
  PagedResponse,
  PluginCatalog,
  PluginMetadataItem,
  PluginMetadataList,
  PluginOverride,
  PluginOverrideList,
  PluginPack,
  PluginPackList,
  PluginSchema,
  UnsafePluginStatus,
  PrecheckResult,
  ReconcileRun,
  ReleaseDetail,
  ReleaseSummary,
  RouteCondition,
  RoutePath,
  TrafficSplit,
  UpstreamCluster,
  CredentialSummary,
  GatewayResourceOption,
  NativeResource,
  NativeResourceKind,
  NativeResourceList,
  NativeResourceWriteResult,
  NativeResourceSettings,
  ResourcePatchInfo,
  SaveResourcePatchResult,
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
  dataPlaneUrl: string | null;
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
  tlsClientCertId: string | null;
  tlsCaCerts: string | null;
}

export interface DestinationPayload {
  host: string;
  port: number;
  weight: number;
  enabled: boolean;
}

export interface CertificatePairPayload {
  cert: string;
  key: string;
}

export interface CertificatePayload {
  name: string;
  usage: string;
  source: string | null;
  pairs: CertificatePairPayload[] | null;
  snis: string[];
  sslProtocols: string[];
  clientCa: string | null;
  clientDepth: number;
  acmeIssuerId: string | null;
  acmeDomains: string[];
  autoRenew: boolean;
}

export interface CertificateIssuerPayload {
  name: string;
  provider: string;
  acmeDirectory: string;
  accountEmail: string;
  renewalLeadDays: number;
  enabled: boolean;
  providerCredentials: Record<string, string> | null;
}

export interface CreateConsumerPayload {
  username: string;
  displayName: string;
  enabled: boolean;
  consumerGroupId: string | null;
}

export interface UpdateConsumerPayload {
  displayName: string;
  enabled: boolean;
  consumerGroupId: string | null;
  version: string;
}

export interface CredentialPayload {
  name: string | null;
  expiresAt: string | null;
  key: string | null;
}

export interface ConsumerGroupPayload {
  name: string;
  description: string | null;
  plugins: Record<string, unknown>;
  clearPluginSecrets?: string[];
  enabled: boolean;
}

export interface GlobalPluginsPayload {
  plugins: Record<string, unknown>;
  clearPluginSecrets?: string[];
  version: string | null;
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
  offline: (id: string) =>
    request<void>(`/api/gateway/deployments/${id}/offline`, { method: "POST" }),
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
  updateIdentityMode: (id: string, payload: { mode: string; version: string }) =>
    request<DeploymentSummary>(`/api/gateway/deployments/${id}/identity-mode`, {
      method: "PUT",
      body: JSON.stringify(payload),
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

export const certificatesApi = {
  list: (
    deploymentId: string,
    query: PagedQuery & { usage?: string; source?: string; status?: string } = {},
  ) =>
    request<PagedResponse<GatewayCertificate>>(
      `/api/gateway/deployments/${deploymentId}/certificates${queryString({ ...query })}`,
    ),
  summary: (deploymentId: string) =>
    request<CertificateSummary>(
      `/api/gateway/deployments/${deploymentId}/certificates/summary`,
    ),
  get: (id: string) => request<GatewayCertificate>(`/api/gateway/certificates/${id}`),
  usage: (id: string) => request<CertificateUsage>(`/api/gateway/certificates/${id}/usage`),
  create: (deploymentId: string, payload: CertificatePayload) =>
    request<GatewayCertificate>(`/api/gateway/deployments/${deploymentId}/certificates`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: CertificatePayload & { version: string }) => {
    const { version, ...certificate } = payload;
    return request<GatewayCertificate>(`/api/gateway/certificates/${id}`, {
      method: "PUT",
      body: JSON.stringify({ certificate, version }),
    });
  },
  remove: (id: string) =>
    request<void>(`/api/gateway/certificates/${id}`, { method: "DELETE" }),
  renew: (id: string) =>
    request<GatewayCertificate>(`/api/gateway/certificates/${id}/renew`, { method: "POST" }),
};

export const certificateIssuersApi = {
  list: () => request<CertificateIssuer[]>("/api/control/certificate-issuers"),
  get: (id: string) =>
    request<CertificateIssuer>(`/api/control/certificate-issuers/${id}`),
  create: (payload: CertificateIssuerPayload) =>
    request<CertificateIssuer>("/api/control/certificate-issuers", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: CertificateIssuerPayload & { version: string }) => {
    const { version, ...issuer } = payload;
    return request<CertificateIssuer>(`/api/control/certificate-issuers/${id}`, {
      method: "PUT",
      body: JSON.stringify({ issuer, version }),
    });
  },
  remove: (id: string) =>
    request<void>(`/api/control/certificate-issuers/${id}`, { method: "DELETE" }),
  test: (id: string) =>
    request<CertificateIssuerTestResult>(`/api/control/certificate-issuers/${id}/test`, {
      method: "POST",
    }),
};

export const consumersApi = {
  list: (deploymentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<GatewayConsumer>>(
      `/api/gateway/deployments/${deploymentId}/consumers${queryString({ ...query })}`,
    ),
  get: (id: string) => request<GatewayConsumer>(`/api/gateway/consumers/${id}`),
  create: (deploymentId: string, payload: CreateConsumerPayload) =>
    request<GatewayConsumer>(`/api/gateway/deployments/${deploymentId}/consumers`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: UpdateConsumerPayload) =>
    request<GatewayConsumer>(`/api/gateway/consumers/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  remove: (id: string) => request<void>(`/api/gateway/consumers/${id}`, { method: "DELETE" }),
  credentials: (id: string) =>
    request<ConsumerCredential[]>(`/api/gateway/consumers/${id}/credentials`),
  createCredential: (id: string, payload: CredentialPayload) =>
    request<CreatedConsumerCredential>(`/api/gateway/consumers/${id}/credentials`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  revokeCredential: (credentialId: string) =>
    request<ConsumerCredential>(`/api/gateway/consumer-credentials/${credentialId}`, {
      method: "DELETE",
    }),
};

export const consumerGroupsApi = {
  list: (deploymentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<GatewayConsumerGroup>>(
      `/api/gateway/deployments/${deploymentId}/consumer-groups${queryString({ ...query })}`,
    ),
  get: (id: string) => request<GatewayConsumerGroup>(`/api/gateway/consumer-groups/${id}`),
  create: (deploymentId: string, payload: ConsumerGroupPayload) =>
    request<GatewayConsumerGroup>(`/api/gateway/deployments/${deploymentId}/consumer-groups`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: ConsumerGroupPayload & { version: string }) => {
    const { version, ...group } = payload;
    return request<GatewayConsumerGroup>(`/api/gateway/consumer-groups/${id}`, {
      method: "PUT",
      body: JSON.stringify({ group, version }),
    });
  },
  remove: (id: string) =>
    request<void>(`/api/gateway/consumer-groups/${id}`, { method: "DELETE" }),
};

export const globalPluginsApi = {
  get: (deploymentId: string) =>
    request<GlobalPlugins>(`/api/gateway/deployments/${deploymentId}/global-plugins`),
  save: (deploymentId: string, payload: GlobalPluginsPayload) =>
    request<GlobalPlugins>(`/api/gateway/deployments/${deploymentId}/global-plugins`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
};

export const pluginMetadataApi = {
  list: (deploymentId: string) =>
    request<PluginMetadataList>(`/api/gateway/deployments/${deploymentId}/plugin-metadata`),
  save: (
    deploymentId: string,
    plugin: string,
    payload: { values: Record<string, unknown>; version: string | null },
  ) =>
    request<PluginMetadataItem>(
      `/api/gateway/deployments/${deploymentId}/plugin-metadata/${encodeURIComponent(plugin)}`,
      { method: "PUT", body: JSON.stringify(payload) },
    ),
  remove: (deploymentId: string, plugin: string) =>
    request<void>(
      `/api/gateway/deployments/${deploymentId}/plugin-metadata/${encodeURIComponent(plugin)}`,
      { method: "DELETE" },
    ),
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
  cancel: (deploymentId: string, releaseId: string) =>
    request<ReleaseSummary>(
      `/api/gateway/deployments/${deploymentId}/releases/${releaseId}/cancel`,
      { method: "POST" },
    ),
  retry: (deploymentId: string, releaseId: string, note: string | null) =>
    request<ReleaseSummary>(
      `/api/gateway/deployments/${deploymentId}/releases/${releaseId}/retry`,
      { method: "POST", body: JSON.stringify({ note }) },
    ),
  finalize: (deploymentId: string, releaseId: string) =>
    request<ReleaseSummary>(
      `/api/gateway/deployments/${deploymentId}/releases/${releaseId}/finalize`,
      { method: "POST" },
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
  /** Typed catalog bundled with the control panel (no deployment probe needed). */
  get: () => request<PluginCatalog>("/api/gateway/plugin-catalog"),
  deployment: (deploymentId: string) =>
    request<DeploymentPluginCatalog>(
      `/api/gateway/deployments/${deploymentId}/plugin-catalog`,
    ),
  schemas: (deploymentId: string) =>
    request<PluginSchema[]>(`/api/gateway/deployments/${deploymentId}/plugin-schemas`),
};

export const gatewayResourcesApi = {
  list: () => request<GatewayResourceOption[]>("/api/gateway/resources"),
};

export const pluginPacksApi = {
  list: () => request<PluginPackList>("/api/gateway/plugin-packs"),
  get: (id: string) => request<PluginPack>(`/api/gateway/plugin-packs/${id}`),
  create: (payload: Record<string, unknown>) =>
    request<PluginPack>("/api/gateway/plugin-packs", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: Record<string, unknown>) =>
    request<PluginPack>(`/api/gateway/plugin-packs/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  remove: (id: string) =>
    request<void>(`/api/gateway/plugin-packs/${id}`, { method: "DELETE" }),
  import: (manifest: string, replace: boolean) =>
    request<PluginPack>("/api/gateway/plugin-packs/import", {
      method: "POST",
      body: JSON.stringify({ manifest, replace }),
    }),
};

export const pluginOverridesApi = {
  list: (deploymentId: string) =>
    request<PluginOverrideList>(`/api/gateway/deployments/${deploymentId}/plugins/overrides`),
  upsert: (deploymentId: string, plugin: string, payload: Record<string, unknown>) =>
    request<PluginOverride>(
      `/api/gateway/deployments/${deploymentId}/plugins/${encodeURIComponent(plugin)}/override`,
      { method: "PUT", body: JSON.stringify(payload) },
    ),
  remove: (deploymentId: string, plugin: string) =>
    request<void>(
      `/api/gateway/deployments/${deploymentId}/plugins/${encodeURIComponent(plugin)}/override`,
      { method: "DELETE" },
    ),
  enable: (deploymentId: string, plugin: string) =>
    request<PluginOverride>(
      `/api/gateway/deployments/${deploymentId}/plugins/${encodeURIComponent(plugin)}/enable`,
      { method: "POST" },
    ),
  disable: (deploymentId: string, plugin: string) =>
    request<PluginOverride>(
      `/api/gateway/deployments/${deploymentId}/plugins/${encodeURIComponent(plugin)}/disable`,
      { method: "POST" },
    ),
};

export const unsafePluginsApi = {
  get: (deploymentId: string) =>
    request<UnsafePluginStatus>(
      `/api/gateway/deployments/${deploymentId}/unsafe-plugins`,
    ),
  request: (deploymentId: string, note: string | null) =>
    request<unknown>(`/api/gateway/deployments/${deploymentId}/unsafe-plugins/request`, {
      method: "POST",
      body: JSON.stringify({ note }),
    }),
  approve: (deploymentId: string, requestId: string) =>
    request<UnsafePluginStatus>(
      `/api/gateway/deployments/${deploymentId}/unsafe-plugins/approve`,
      { method: "POST", body: JSON.stringify({ requestId }) },
    ),
  disable: (deploymentId: string) =>
    request<UnsafePluginStatus>(
      `/api/gateway/deployments/${deploymentId}/unsafe-plugins/disable`,
      { method: "POST" },
    ),
};

export interface CreateNativeResourcePayload {
  kind: NativeResourceKind;
  resourceId: string;
  body: unknown;
  secretFields: string[];
  enabled: boolean;
}

export interface UpdateNativeResourcePayload {
  body: unknown;
  secretFields: string[];
  enabled: boolean;
  version: string;
}

export const nativeResourcesApi = {
  list: (deploymentId: string) =>
    request<NativeResourceList>(
      `/api/gateway/deployments/${deploymentId}/native-resources`,
    ),
  get: (deploymentId: string, kind: string, resourceId: string) =>
    request<NativeResource>(
      `/api/gateway/deployments/${deploymentId}/native-resources/${kind}/${encodeURIComponent(resourceId)}`,
    ),
  create: (deploymentId: string, payload: CreateNativeResourcePayload) =>
    request<NativeResourceWriteResult>(
      `/api/gateway/deployments/${deploymentId}/native-resources`,
      { method: "POST", body: JSON.stringify(payload) },
    ),
  update: (deploymentId: string, kind: string, resourceId: string, payload: UpdateNativeResourcePayload) =>
    request<NativeResourceWriteResult>(
      `/api/gateway/deployments/${deploymentId}/native-resources/${kind}/${encodeURIComponent(resourceId)}`,
      { method: "PUT", body: JSON.stringify(payload) },
    ),
  remove: (deploymentId: string, kind: string, resourceId: string) =>
    request<void>(
      `/api/gateway/deployments/${deploymentId}/native-resources/${kind}/${encodeURIComponent(resourceId)}`,
      { method: "DELETE" },
    ),
  importOne: (deploymentId: string, kind: NativeResourceKind, resourceId: string) =>
    request<NativeResourceWriteResult>(
      `/api/gateway/deployments/${deploymentId}/native-resources/import`,
      { method: "POST", body: JSON.stringify({ kind, resourceId }) },
    ),
  updateSettings: (deploymentId: string, enabled: boolean, version: string) =>
    request<NativeResourceSettings>(
      `/api/gateway/deployments/${deploymentId}/native-resources/settings`,
      { method: "PUT", body: JSON.stringify({ enabled, version }) },
    ),
};

export const resourcePatchesApi = {
  get: (deploymentId: string, kind: string, resourceId: string) =>
    request<ResourcePatchInfo>(
      `/api/gateway/deployments/${deploymentId}/resources/${kind}/${encodeURIComponent(resourceId)}/patch`,
    ),
  save: (deploymentId: string, kind: string, resourceId: string, patch: unknown, version: string | null) =>
    request<SaveResourcePatchResult>(
      `/api/gateway/deployments/${deploymentId}/resources/${kind}/${encodeURIComponent(resourceId)}/patch`,
      { method: "PUT", body: JSON.stringify({ patch, version }) },
    ),
  remove: (deploymentId: string, kind: string, resourceId: string) =>
    request<void>(
      `/api/gateway/deployments/${deploymentId}/resources/${kind}/${encodeURIComponent(resourceId)}/patch`,
      { method: "DELETE" },
    ),
};
