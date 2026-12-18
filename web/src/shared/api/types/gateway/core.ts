export interface CredentialSummary {
  adminKeyFingerprint: string;
  viewerKeyFingerprint: string;
  updatedAt: string;
}

export type GatewayKind = "managed" | "external";

export interface GatewayCapabilities {
  configure: boolean;
  publish: boolean;
  reconcile: boolean;
  pluginInstall: boolean;
  certificatePush: boolean;
  agentEnroll: boolean;
  deregisterMode: "purge" | "registry_only";
}

export interface GatewayRegistryEntry {
  id: string;
  name: string;
  /** 宿主节点；用于判断应用与网关是否同物理机。 */
  hostNodeId: string | null;
  hostNodeName: string | null;
  kind: GatewayKind;
  adminUrl: string;
  dataPlaneUrl: string | null;
  healthStatus: string;
  healthLatencyMs: number | null;
  healthCheckedAt: string | null;
  apisixVersion: string | null;
  cardoAuthVersion: string | null;
  cardoAuthPresent: boolean | null;
  identityMode: "cardo" | "native" | "hybrid";
  targetReleaseId: string | null;
  appliedReleaseId: string | null;
  hasOpenDrift: boolean;
  agentCount: number;
  onlineAgentCount: number;
  capabilities: GatewayCapabilities;
  /** 自动注册来源：应用商店部署 ID；手工创建的网关为 null。 */
  sourceAppDeploymentId: string | null;
  updatedAt: string;
  version: string | null;
}

export interface GatewayRegistrySummary {
  total: number;
  managed: number;
  external: number;
  healthy: number;
  attention: number;
}

export interface GatewayRegistryUpdatePayload {
  kind: GatewayKind;
  certificatePushEnabled: boolean;
  cardoAuthVersion: string | null;
  version: string;
}

export interface DriftCheck {
  checkedAt: string;
  ok: boolean;
  hasDrift: boolean;
  summary: string | null;
  error: string | null;
}

export interface DeploymentSummary {
  id: string;
  hostNodeId: string | null;
  hostNodeName: string | null;
  name: string;
  adminUrl: string;
  dataPlaneUrl: string | null;
  regionLabel: string | null;
  longitude: number | null;
  latitude: number | null;
  apisixVersion: string | null;
  pluginInventoryHash: string | null;
  pluginCatalogHash: string | null;
  pluginCatalogUpdatedAt: string | null;
  streamSupported: boolean | null;
  streamProbeError: string | null;
  streamProbedAt: string | null;
  identityMode: "cardo" | "native" | "hybrid";
  kind: GatewayKind;
  certificatePushEnabled: boolean;
  cardoAuthVersion: string | null;
  cardoAuthPresent: boolean | null;
  capabilities: GatewayCapabilities;
  unsafePluginsEnabled: boolean;
  nativeResourcesEnabled: boolean;
  pluginInstallationsEnabled: boolean;
  autoReconcileEnabled: boolean;
  autoReconcileCooldownMinutes: number;
  lastAutoReconcileAt: string | null;
  lastHealthStatus: string;
  lastHealthLatencyMs: number | null;
  lastHealthError: string | null;
  lastHealthAt: string | null;
  targetReleaseId: string | null;
  appliedReleaseId: string | null;
  sortOrder: number;
  applicationCount: number;
  routeCount: number;
  clusterCount: number;
  credential: CredentialSummary | null;
  /** 自动注册来源：应用商店部署 ID；手工创建的网关为 null。 */
  sourceAppDeploymentId: string | null;
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface DeploymentDetail {
  summary: DeploymentSummary;
  destinationCount: number;
  latestSnapshotVersion: number | null;
  latestReleaseStatus: string | null;
}

export interface GatewayApplication {
  id: string;
  deploymentId: string;
  name: string;
  description: string | null;
  resourceIdentifier: string | null;
  resourceDisplayName: string | null;
  enabled: boolean;
  routeCount: number;
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface Destination {
  id: string;
  clusterId: string;
  host: string;
  port: number;
  weight: number;
  enabled: boolean;
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface DeploymentProbe {
  healthStatus: string;
  statusCode: number | null;
  latencyMs: number;
  version: string | null;
  adminKeyValid: boolean;
  viewerKeyValid: boolean;
  pluginCount: number;
  streamPluginCount: number;
  streamSupported: boolean | null;
  streamError: string | null;
  pluginCatalogHash: string | null;
  error: string | null;
  checkedAt: string;
  catalogWarning: string | null;
  cardoAuthPresent: boolean | null;
  cardoAuthVersion: string | null;
}

export interface NetworkProbeResult {
  reachable: boolean;
  latencyMs: number;
  error: string | null;
  via: string;
}

export interface CloneResult {
  sourceDeploymentId: string;
  targetDeploymentId: string;
  applications: number;
  routes: number;
  clusters: number;
  destinations: number;
  certificates: number;
  consumers: number;
  consumerGroups: number;
  globalPlugins: number;
  pluginMetadata: number;
  nativeResources: number;
  resourcePatches: number;
}

export interface PagedResponse<T> {
  items: T[];
  total: number;
}

export interface CredentialRotation {
  credential: CredentialSummary;
  adminKeyValid: boolean;
  viewerKeyValid: boolean;
  pendingActivation: boolean;
  rotatedAt: string | null;
}
