export interface AppPackageSummary {
  id: string;
  slug: string;
  name: string;
  description: string | null;
  iconUrl: string | null;
  source: "builtin" | "uploaded";
  system: boolean;
  currentVersion: string | null;
  versionCount: number;
  deploymentCount: number;
  updatedAt: string;
}

export interface AppPackageVersionSummary {
  id: string;
  version: string;
  sha256: string;
  signature: string;
  releaseNotes: string | null;
  publishedByName: string | null;
  publishedAt: string;
}

export interface AppPackageDetail {
  summary: AppPackageSummary;
  manifest: string;
  versions: AppPackageVersionSummary[];
}

export interface AppPackageListResponse {
  items: AppPackageSummary[];
  total: number;
}

export interface AppStoreSummary {
  total: number;
  system: number;
  deployments: number;
}

export interface ComposeImportResult {
  manifest: string | null;
  warnings: string[];
  errors: string[];
}

export interface AppPlacementNode {
  id: string;
  name: string;
  online: boolean;
  maintenanceMode: boolean;
  os: string | null;
  arch: string | null;
  cpuCores: number;
  memoryBytes: number;
  dockerAvailable: boolean;
  dockerVersion: string | null;
  appDeployCapable: boolean;
  processDeployCapable?: boolean;
  tags: string[];
  deploymentCount: number;
  eligible: boolean;
  reasons: string[];
}

export interface AppPlacementResponse {
  items: AppPlacementNode[];
}

export interface AppPortRequest {
  containerName: string;
  portName: string;
  hostPort: number;
}

export interface CreateAppDeploymentPayload {
  name: string;
  packageVersionId: string;
  placementMode: "node" | "labels";
  nodeId?: string | null;
  tags?: string[] | null;
  config?: Record<string, string> | null;
  secrets?: Record<string, string> | null;
  ports: AppPortRequest[];
}

export interface AppOperationPayload {
  action: string;
  packageVersionId?: string | null;
  targetRevisionId?: string | null;
  config?: Record<string, string> | null;
  secrets?: Record<string, string> | null;
  ports?: AppPortRequest[] | null;
  purgeVolumes?: boolean;
}

export interface AppDeploymentPortSummary {
  containerName: string;
  portName: string;
  protocol: string;
  hostPort: number;
  containerPort: number;
}

export interface AppDeploymentSummary {
  id: string;
  name: string;
  packageId: string;
  packageSlug: string;
  packageName: string;
  system: boolean;
  packageVersion: string;
  nodeId: string;
  nodeName: string;
  placementMode: "node" | "labels";
  placementTags: string[];
  status: string;
  health: string;
  targetRevisionNumber: number | null;
  appliedRevisionNumber: number | null;
  ports: AppDeploymentPortSummary[];
  lastCheckedAt: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface AppDeploymentListResponse {
  items: AppDeploymentSummary[];
  total: number;
}

export interface AppDeploymentRevisionSummary {
  id: string;
  number: number;
  packageVersion: string;
  reason: string;
  sourceRevisionId: string | null;
  contentHash: string;
  createdByName: string | null;
  createdAt: string;
}

export interface AppDeploymentStepSummary {
  sequence: number;
  phase: string;
  status: string;
  message: string | null;
  startedAt: string;
  completedAt: string | null;
}

export interface AppDeploymentOperationSummary {
  id: string;
  revisionId: string | null;
  action: string;
  status: string;
  requestedByName: string | null;
  approvedByName: string | null;
  approvedAt: string | null;
  expiresAt: string | null;
  error: string | null;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
  steps: AppDeploymentStepSummary[];
}

export interface AppContainerState {
  name: string;
  containerId: string;
  state: string;
  health: string | null;
  image: string;
  startedAt: string | null;
}

export interface AppCheckResponse {
  checkedAt: string;
  ok: boolean;
  summary: string;
  error: string | null;
  containers: AppContainerState[];
  diffs: string[];
}

export interface AppDeploymentDetail {
  summary: AppDeploymentSummary;
  packageVersionId: string;
  config: Record<string, string>;
  secretKeys: string[];
  revisions: AppDeploymentRevisionSummary[];
  operations: AppDeploymentOperationSummary[];
  lastCheck: AppCheckResponse | null;
}

export interface AppSigningKeyResponse {
  publicKey: string;
}

export interface AppArtifactResponse {
  id: string;
  url: string;
  sha256: string;
  size: number;
  fileName: string;
}

export interface AppManifestPort {
  name: string;
  containerPort: number;
  protocol: string;
  defaultHostPort: number | null;
}

export interface AppManifestParameter {
  key: string;
  label: string;
  description: string | null;
  type: "string" | "int" | "bool" | "secret";
  required: boolean;
  default: string | null;
  pattern: string | null;
}

export interface AppManifestEnv {
  name: string;
  value?: string | null;
  fromParameter?: string | null;
}

export interface AppManifestVolumeView {
  name: string;
  containerPath: string;
  readOnly: boolean;
}

export interface AppManifestFileView {
  path: string;
  content: string;
  mode: number;
}

export interface AppManifestResourcesView {
  cpus?: number | null;
  memoryBytes?: number | null;
}

export interface AppManifestHealthCheckView {
  command?: string[];
  intervalSeconds?: number;
  timeoutSeconds?: number;
  retries?: number;
  startPeriodSeconds?: number;
}

export interface AppManifestProcessFileView {
  path: string;
  content: string;
  mode: number;
}

export interface AppManifestProcessView {
  name: string;
  artifactUrl?: string | null;
  sha256?: string | null;
  command?: string;
  args?: string[];
  workingDir?: string | null;
  user?: string | null;
  env?: AppManifestEnv[];
  files?: AppManifestProcessFileView[];
  ports: AppManifestPort[];
  restartPolicy?: string;
  healthCheck?: AppManifestHealthCheckView | null;
}

export interface AppManifestView {
  apiVersion: string;
  kind: string;
  metadata: {
    slug: string;
    name: string;
    version: string;
    description: string | null;
    system: boolean;
    vendor?: string | null;
    iconUrl?: string | null;
  };
  spec: {
    runtime?: "container" | "process";
    containers: Array<{
      name: string;
      image: string;
      command?: string[];
      args?: string[];
      env?: AppManifestEnv[];
      ports: AppManifestPort[];
      volumes: AppManifestVolumeView[];
      files?: AppManifestFileView[];
      resources?: AppManifestResourcesView | null;
      healthCheck?: AppManifestHealthCheckView | null;
    }>;
    processes?: AppManifestProcessView[];
    parameters: AppManifestParameter[];
    dependsOn: string[];
    constraints: { os: string; arch: string[]; tags: string[] };
    hooks?: { postStart?: string[]; preStop?: string[] };
  };
}

// ---- 自由部署与网关暴露（Batch 3）----

export interface FreeformPort {
  portName: string;
  containerPort: number;
  hostPort: number;
  protocol: "tcp" | "udp";
}

export interface FreeformHealthCheck {
  type: "command" | "http" | "tcp";
  command?: string[] | null;
  url?: string | null;
  port?: number | null;
  intervalSeconds?: number;
  timeoutSeconds?: number;
  retries?: number;
}

export interface FreeformContainerSpec {
  image: string;
  registryServer?: string | null;
  registryUsername?: string | null;
  volumes?: { name: string; containerPath: string; readOnly: boolean }[] | null;
  binds?: { source: string; containerPath: string; readOnly: boolean }[] | null;
  files?: Record<string, string> | null;
  cpus?: number | null;
  memoryBytes?: number | null;
  restartPolicy?: string | null;
  networkMode?: string | null;
  healthCheck?: FreeformHealthCheck | null;
  postStart?: string[] | null;
  preStop?: string[] | null;
  readOnlyRootfs?: boolean;
}

export interface FreeformProcessSpec {
  artifactUrl?: string | null;
  sha256?: string | null;
  command: string;
  args?: string[] | null;
  workingDir?: string | null;
  user?: string | null;
  dataDirs?: string[] | null;
  logMode?: "journal" | "file";
  logMaxSizeMB?: number | null;
  logMaxFiles?: number | null;
  enableOnBoot?: boolean;
  killSignal?: string | null;
  timeoutStopSeconds?: number | null;
  restartDelaySeconds?: number | null;
  after?: string | null;
  requires?: string | null;
  execReload?: string | null;
  cpuQuota?: string | null;
  memoryMax?: string | null;
  memoryHigh?: string | null;
  tasksMax?: number | null;
  limitNOFILE?: number | null;
  noNewPrivileges?: boolean;
  protectSystem?: "strict" | "full" | "yes" | null;
  readWritePaths?: string[] | null;
  healthCheck?: FreeformHealthCheck | null;
  artifacts?: { arch: string; url: string; sha256: string }[] | null;
}

export interface FreeformDeploymentPayload {
  name: string;
  nodeId: string;
  runtime: "container" | "process";
  container?: FreeformContainerSpec | null;
  process?: FreeformProcessSpec | null;
  environment?: Record<string, string> | null;
  secrets?: Record<string, string> | null;
  ports?: FreeformPort[] | null;
  placementMode?: string;
  config?: Record<string, string> | null;
}

export interface FreeformDeploymentResult {
  deploymentId: string;
  packageId: string;
  packageSlug: string;
  packageVersion: string;
  manifest: string;
}

export interface ExposeToGatewayPayload {
  gatewayDeploymentId: string;
  applicationName: string;
  networkMode: "same-host" | "lan" | "tunnel" | "public" | "custom";
  targetPort: number;
  protocol: "http" | "tcp" | "udp";
  serverId?: string | null;
  upstreamHost?: string | null;
  domain?: string | null;
  pathPrefix: string;
  authMode: "public" | "login" | "role" | "api_key";
  resourceIdentifier?: string | null;
  consumerGroupId?: string | null;
  roleScopes?: string | null;
  listenPort?: number | null;
  sourceType: "node" | "container" | "deployment";
  sourceId: string;
}

export interface GatewayExposureResult {
  gatewayDeploymentId: string;
  applicationId: string;
  clusterId: string;
  routeId: string;
  routeName: string;
  upstreamHost: string;
  targetPort: number;
  accessUrl: string;
  published: boolean;
  releaseId: string | null;
  publishWarning: string | null;
}

export interface GatewayExposureItem {
  gatewayDeploymentId: string;
  routeId: string;
  routeName: string;
  applicationId: string;
  applicationName: string;
  kind: string;
  hosts: string[];
  paths: string[];
  upstreamHost: string;
  upstreamPort: number;
  listenPort: number | null;
  protection: string;
  sourceType: string | null;
  sourceId: string | null;
  enabled: boolean;
  createdAt: string;
}

export interface GatewayExposureList {
  items: GatewayExposureItem[];
}
