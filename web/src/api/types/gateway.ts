export interface CredentialSummary {
  adminKeyFingerprint: string;
  viewerKeyFingerprint: string;
  updatedAt: string;
}

export interface GatewayEnvironment {
  id: string;
  name: string;
  description: string | null;
  sortOrder: number;
  deploymentCount: number;
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface DeploymentSummary {
  id: string;
  environmentId: string;
  environmentName: string;
  name: string;
  adminUrl: string;
  apisixVersion: string | null;
  pluginInventoryHash: string | null;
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

export interface UpstreamCluster {
  id: string;
  deploymentId: string;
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
  routeCount: number;
  destinations: Destination[];
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface GatewayRoute {
  id: string;
  deploymentId: string;
  applicationId: string;
  applicationName: string;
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
  upstreamClusterName: string;
  plugins: Record<string, unknown>;
  enabled: boolean;
  warnings: string[];
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface ChangesetItem {
  kind: string;
  id: string;
  name: string;
  change: string;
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

export interface ReleaseSummary {
  id: string;
  deploymentId: string;
  snapshotId: string | null;
  version: number | null;
  status: string;
  source: string;
  targetReleaseId: string | null;
  previousReleaseId: string | null;
  changeCount: number;
  note: string | null;
  failureSummary: string | null;
  executorId: string | null;
  createdAt: string;
  createdBy: string | null;
  startedAt: string | null;
  completedAt: string | null;
}

export interface ReleaseStep {
  id: string;
  sequence: number;
  phase: string;
  action: string;
  kind: string | null;
  resourceId: string | null;
  before: string | null;
  after: string | null;
  httpStatus: number | null;
  error: string | null;
  compensationStatus: string | null;
  startedAt: string;
  completedAt: string | null;
}

export interface ReleaseDetail {
  summary: ReleaseSummary;
  diff: Record<string, unknown>;
  validation: Record<string, unknown>;
  steps: ReleaseStep[];
}

export interface PrecheckResult {
  canPublish: boolean;
  blocking: CompileIssue[];
  warnings: string[];
  apisixVersion: string | null;
  pluginCount: number;
  adminKeyValid: boolean;
  viewerKeyValid: boolean;
  checkedAt: string;
}

export interface DriftItem {
  kind: string;
  resourceId: string;
  type: string;
  expectedHash: string | null;
  observedHash: string | null;
  modifiedIndex: number | null;
}

export interface DriftReport {
  id: string;
  deploymentId: string;
  releaseId: string | null;
  status: string;
  detectedAt: string;
  resolvedAt: string | null;
  summary: string | null;
  items: DriftItem[];
  convergenceState: string;
}

export interface ReconcileRun {
  id: string;
  deploymentId: string;
  releaseId: string | null;
  status: string;
  startedAt: string;
  completedAt: string | null;
  errorSummary: string | null;
  steps: unknown[];
}

export interface PluginField {
  name: string;
  type: string;
  required: boolean;
  description: string | null;
  enumValues: string[] | null;
  min: number | null;
  max: number | null;
  default: unknown;
}

export interface PluginDefinition {
  name: string;
  displayName: string;
  description: string;
  fields: PluginField[];
}

export interface PluginCatalog {
  plugins: PluginDefinition[];
}

export interface GatewayResourceOption {
  identifier: string;
  displayName: string;
  enabled: boolean;
  scopes: string[];
}

export interface DeploymentProbe {
  healthStatus: string;
  statusCode: number | null;
  latencyMs: number;
  version: string | null;
  adminKeyValid: boolean;
  viewerKeyValid: boolean;
  pluginCount: number;
  error: string | null;
  checkedAt: string;
}

export interface CloneResult {
  sourceDeploymentId: string;
  targetDeploymentId: string;
  applications: number;
  routes: number;
  clusters: number;
  destinations: number;
}

export interface PagedResponse<T> {
  items: T[];
  total: number;
}
