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
  scope: string;
  targetReleaseId: string | null;
  previousReleaseId: string | null;
  changeCount: number;
  note: string | null;
  failureSummary: string | null;
  executorId: string | null;
  createdAt: string;
  createdBy: string | null;
  createdByName: string | null;
  startedAt: string | null;
  completedAt: string | null;
  cancelRequestedAt: string | null;
  retryOf: string | null;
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
  dependsOn: string | null;
  dependsOnValues: string[] | null;
}

export interface PluginDefinition {
  name: string;
  displayName: string;
  description: string;
  fields: PluginField[];
  positions: string[];
  requiresConsumer: boolean;
  requiresApiKeyAuth: boolean;
  requiredUpstreamScheme: string | null;
  hasMetadataSchema: boolean;
  formMode: string;
  secretFields: string[];
  available: boolean;
  trusted: boolean;
  warning: string | null;
  source: string;
  overridden: boolean;
  authPlane?: string | null;
  generatedBy?: string | null;
  requiresCredentialType?: string | null;
}

export interface PluginCatalog {
  plugins: PluginDefinition[];
}

export interface SchemaPlugin {
  name: string;
  positions: string[];
  hasMetadataSchema: boolean;
  isStream: boolean;
  requiresConsumer: boolean;
  requiresApiKeyAuth: boolean;
  requiredUpstreamScheme: string | null;
  secretFields: string[];
  available: boolean;
  trusted: boolean;
  warning: string | null;
  source: string;
  overridden: boolean;
  authPlane?: string | null;
  generatedBy?: string | null;
  requiresCredentialType?: string | null;
}

export interface AuthPluginCoverage {
  name: string;
  coveredBy: string;
}

export interface DeploymentPluginCatalog {
  deploymentId: string;
  apisixVersion: string | null;
  catalogHash: string | null;
  updatedAt: string | null;
  httpPluginCount: number;
  streamPluginCount: number;
  typed: PluginDefinition[];
  schemaDriven: SchemaPlugin[];
  streamPlugins: string[];
  rejected: string[];
  identityCovered: AuthPluginCoverage[];
  credentialTypes: CredentialType[];
}

export interface PluginSchema {
  name: string;
  schema: string;
}

export interface GlobalPlugins {
  deploymentId: string;
  plugins: Record<string, unknown>;
  updatedAt: string;
  version: string | null;
}

export interface PluginMetadataItem {
  plugin: string;
  displayName: string;
  schema: string;
  values: Record<string, unknown> | null;
  updatedAt: string | null;
  version: string | null;
}

export interface PluginMetadataList {
  deploymentId: string;
  probedAt: string | null;
  items: PluginMetadataItem[];
}

export interface GatewayConsumer {
  id: string;
  deploymentId: string;
  username: string;
  displayName: string;
  enabled: boolean;
  consumerGroupId: string | null;
  consumerGroupName: string | null;
  credentialCount: number;
  bindingCount: number;
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface ConsumerCredential {
  id: string;
  consumerId: string;
  type: string;
  name: string | null;
  identifier: string | null;
  secretPrefix: string;
  config: Record<string, unknown>;
  expiresAt: string | null;
  revokedAt: string | null;
  createdAt: string;
  updatedAt: string;
  version: string | null;
}

export interface CreatedConsumerCredential {
  credential: ConsumerCredential;
  secrets: Record<string, string>;
}

export interface CredentialType {
  type: string;
  displayName: string;
  schema: string;
  secretFields: string[];
  identityField: string | null;
}

export interface GatewayConsumerGroup {
  id: string;
  deploymentId: string;
  name: string;
  description: string | null;
  plugins: Record<string, unknown>;
  enabled: boolean;
  consumerCount: number;
  bindingCount: number;
  createdAt: string;
  updatedAt: string;
  version: string | null;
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

export interface PluginPackVersionSummary {
  id: string;
  version: string;
  status: string;
  signatureStatus: string;
  hasArchive: boolean;
  uploadedAt: string;
  approvedAt: string | null;
}

export interface PluginPack {
  id: string;
  name: string;
  displayName: string;
  packageVersion: string;
  category: string | null;
  description: string | null;
  schema: string;
  metadataSchema: string | null;
  uiSchema: string | null;
  positions: string[];
  encryptFields: string[];
  versionRange: string | null;
  docsUrl: string | null;
  source: string;
  status: string;
  createdAt: string;
  updatedAt: string;
  version: string | null;
  currentVersionId: string | null;
  signatureStatus: string | null;
  hasArchive: boolean;
  versions: PluginPackVersionSummary[];
}

export interface PluginPackVersion {
  id: string;
  packId: string;
  name: string;
  displayName: string;
  version: string;
  status: string;
  signatureStatus: string;
  signingKeyId: string | null;
  archiveSha256: string | null;
  archiveSize: number | null;
  hasArchive: boolean;
  manifest: string;
  uploadedAt: string;
  approvedAt: string | null;
  warnings: string[];
}

export interface PluginSigningKey {
  id: string;
  keyId: string;
  name: string;
  algorithm: string;
  publicKey: string;
  enabled: boolean;
  createdAt: string;
  disabledAt: string | null;
}

export interface PluginInstallationAgentStatus {
  agentId: string;
  name: string;
  status: string;
  error: string | null;
  instanceId: string | null;
  instanceName: string | null;
}

export interface PluginInstallationSkippedTarget {
  instanceId: string | null;
  name: string;
  reasonCode: string;
}

export interface PluginInstallation {
  id: string;
  deploymentId: string;
  pluginName: string;
  packId: string;
  versionId: string | null;
  version: string | null;
  previousVersionId: string | null;
  operation: string;
  status: string;
  requestedAt: string;
  finishedAt: string | null;
  error: string | null;
  note: string | null;
  agents: PluginInstallationAgentStatus[];
  skipped: PluginInstallationSkippedTarget[];
}

export interface PluginInstallationStep {
  id: string;
  agentId: string | null;
  instanceId: string | null;
  commandId: string | null;
  stage: string;
  status: string;
  startedAt: string | null;
  finishedAt: string | null;
  detail: string | null;
  error: string | null;
}

export interface GatewayAgentInfo {
  id: string;
  deploymentId: string;
  name: string;
  status: string;
  agentVersion: string | null;
  os: string | null;
  arch: string | null;
  capabilities: string;
  certificateSerial: string | null;
  certificateExpiresAt: string | null;
  lastSeenAt: string | null;
  online: boolean;
  lastError: string | null;
  enrolledAt: string;
  revokedAt: string | null;
  instanceId: string | null;
  instanceName: string | null;
  lastErrorCode: string | null;
  lastErrorAt: string | null;
  reenrollRequired: boolean;
}

export interface AgentEnrollmentToken {
  token: string;
  expiresAt: string;
  panelUrl: string;
  serverCertificateSha256: string;
}

export interface StreamListener {
  protocol: "tcp" | "udp";
  port: number;
  tls: boolean;
  tlsPassthrough: boolean;
}

export interface StreamProfile {
  deploymentId: string;
  listeners: StreamListener[];
  revision: number;
  status: string;
  appliedRevision: number | null;
  appliedAt: string | null;
  lastError: string | null;
  version: string | null;
}

export interface PluginPackList {
  items: PluginPack[];
}

export interface PluginOverride {
  pluginName: string;
  enabled: boolean;
  displayName: string | null;
  category: string | null;
  positions: string[] | null;
  uiSchema: string | null;
  encryptFields: string[];
  trusted: boolean;
  notes: string | null;
  updatedAt: string;
  version: string | null;
}

export interface PluginOverrideList {
  deploymentId: string;
  items: PluginOverride[];
}

export interface UnsafePluginRequestInfo {
  id: string;
  status: string;
  requestedBy: string;
  requestedByName: string;
  requestedAt: string;
  approvedBy: string | null;
  approvedByName: string | null;
  approvedAt: string | null;
  note: string | null;
}

export interface UnsafePluginStatus {
  deploymentId: string;
  enabled: boolean;
  requests: UnsafePluginRequestInfo[];
}

export type NativeResourceKind = "service" | "plugin_config" | "proto";

export interface NativeResourceDependency {
  kind: string;
  resourceId: string;
}

export interface NativeResource {
  kind: NativeResourceKind;
  resourceId: string;
  enabled: boolean;
  source: "manual" | "imported";
  body: unknown;
  secretFields: string[];
  dependencies: NativeResourceDependency[];
  createdAt: string;
  updatedAt: string;
  createdBy: string | null;
  version: string | null;
}

export interface NativeResourceList {
  deploymentId: string;
  enabled: boolean;
  patchCount: number;
  items: NativeResource[];
}

export interface NativeResourceWriteResult {
  resource: NativeResource;
  warnings: string[];
  schemaValidated: boolean;
}

export interface NativeResourceSettings {
  enabled: boolean;
  resourceCount: number;
  patchCount: number;
}

export interface ResourcePatchInfo {
  kind: string;
  resourceId: string;
  patch: unknown;
  updatedAt: string | null;
  updatedBy: string | null;
  version: string | null;
}

export interface SaveResourcePatchResult {
  patch: ResourcePatchInfo;
  warnings: string[];
  schemaValidated: boolean;
}

export interface CredentialRotation {
  credential: CredentialSummary;
  adminKeyValid: boolean;
  viewerKeyValid: boolean;
  pendingActivation: boolean;
  rotatedAt: string | null;
}

export interface DriftDisposition {
  id: string;
  deploymentId: string;
  kind: string;
  resourceId: string;
  itemType: string;
  observedHash: string;
  action: "accept" | "ignore";
  note: string | null;
  expiresAt: string | null;
  createdAt: string;
  createdByName: string | null;
  revokedAt: string | null;
}

export interface DriftDispositionPayload {
  kind: string;
  resourceId: string;
  itemType: string;
  observedHash: string;
  action: "accept" | "ignore";
  note: string | null;
  expiresAt?: string | null;
}

export interface DriftFixResult {
  ok: boolean;
  mode: "reconcile" | "delete";
  runStatus: string | null;
  error: string | null;
}

export interface ObservedResourceItem {
  kind: string;
  resourceId: string;
  managed: boolean;
  type: "managed" | "external";
  name: string | null;
  hash: string;
  modifiedIndex: number | null;
  observedAt: string;
}

export interface ObservedResourceList {
  items: ObservedResourceItem[];
  total: number;
  observedAt: string | null;
}

export interface ObservedResourceDetail {
  kind: string;
  resourceId: string;
  managed: boolean;
  observed: unknown;
  expected: unknown;
  modifiedIndex: number | null;
  observedAt: string;
}

export interface CapabilityProfile {
  deploymentId: string;
  apisixVersion: string | null;
  httpPlugins: string[];
  streamPlugins: string[];
  streamSupported: boolean | null;
  controlApiSupported: boolean | null;
  cardoAuthPresent: boolean | null;
  cardoAuthVersion: string | null;
  catalogHash: string | null;
  warnings: string[];
  probedAt: string;
  verdict: "compatible" | "warning" | "blocking";
}

export interface UpgradeCheck {
  storedVersion: string | null;
  liveVersion: string | null;
  versionChanged: boolean;
  addedHttpPlugins: string[];
  removedHttpPlugins: string[];
  addedStreamPlugins: string[];
  removedStreamPlugins: string[];
  streamSupportedChanged: boolean;
  catalogHashChanged: boolean;
  verdict: "compatible" | "warning" | "blocking";
  warnings: string[];
  checkedAt: string;
}

export interface RestoreCounts {
  applications: number;
  routes: number;
  clusters: number;
  destinations: number;
  certificates: number;
  consumers: number;
  consumerGroups: number;
  credentials: number;
  globalPlugins: number;
  pluginMetadata: number;
  nativeResources: number;
  patches: number;
}

export interface RestorePreview {
  canRestore: boolean;
  counts: RestoreCounts;
  conflicts: string[];
  warnings: string[];
}

export interface RestoreResult {
  deploymentId: string;
  counts: RestoreCounts;
  warnings: string[];
}

export type DeclarativeItemAction = "unchanged" | "adopt" | "conflict" | "invalid";

export interface DeclarativeItem {
  kind: string;
  id: string;
  action: DeclarativeItemAction;
  reason: string | null;
}

export interface DeclarativeImportResult {
  mode: "validate" | "adopt-native";
  dryRun: boolean;
  canApply: boolean;
  counts: {
    total: number;
    unchanged: number;
    adopt: number;
    conflict: number;
    invalid: number;
  };
  items: DeclarativeItem[];
  warnings: string[];
}

export interface DeclarativeSecretInput {
  kind: string;
  resourceId: string;
  fieldPath: string;
  value: string;
}

export type GatewayInstanceRole = "primary" | "member";
export type GatewayAgentMode = "external" | "sidecar" | "none";

export interface GatewayEndpoint {
  id: string;
  role: "admin" | "metrics" | "http" | "https" | "tcp" | "udp";
  scheme: "http" | "https" | "tcp" | "udp";
  host: string;
  port: number;
  path: string;
  scope: "loopback" | "internal" | "public";
  source: "declared" | "observed" | "legacy";
  tlsVerify: boolean;
  enabled: boolean;
}

export interface GatewayEndpointInput {
  role: GatewayEndpoint["role"];
  scheme: GatewayEndpoint["scheme"];
  host: string;
  port: number;
  path?: string;
  scope?: GatewayEndpoint["scope"];
  tlsVerify?: boolean;
  enabled?: boolean;
}

export interface GatewayInstance {
  id: string;
  deploymentId: string;
  name: string;
  role: GatewayInstanceRole;
  enabled: boolean;
  agentMode: GatewayAgentMode;
  agentId: string | null;
  hostNodeId: string | null;
  runtimeProvider: string | null;
  runtimeResourceRef: string | null;
  runtimeConfigHash: string | null;
  runtimeValidationError: string | null;
  streamPortRangeSource: string | null;
  runtimeLimits: string;
  observedPortMappings: string;
  streamPortRangeStart: number | null;
  streamPortRangeEnd: number | null;
  apisixVersion: string | null;
  lastHealthStatus: string;
  lastHealthError: string | null;
  lastHealthAt: string | null;
  observedAt: string | null;
  endpoints: GatewayEndpoint[];
}

export interface GatewayInstanceInput {
  name: string;
  role?: GatewayInstanceRole;
  enabled?: boolean;
  agentMode?: GatewayAgentMode;
  runtimeProvider?: string | null;
  runtimeResourceRef?: string | null;
  streamPortRangeStart?: number | null;
  streamPortRangeEnd?: number | null;
  endpoints?: GatewayEndpointInput[];
}

export interface GatewayInstanceList {
  deploymentId: string;
  items: GatewayInstance[];
}

export interface GatewayInstanceRuntimeCapability {
  kind: string;
  available: boolean;
  reasonCode: string | null;
  engineName: string | null;
  engineVersion: string | null;
  running: boolean;
  image: string | null;
  resourceRef: string | null;
  configPath: string | null;
  pluginsPath: string | null;
  configWritable: boolean;
  pluginsWritable: boolean;
  operations: string[];
}

export interface GatewayInstancePortRangeCapability {
  start: number | null;
  end: number | null;
  source: string | null;
  validationError: string | null;
  observedMappings: Array<{
    containerPort: number;
    hostIp: string | null;
    hostPort: number;
    protocol: string;
  }>;
}

export interface GatewayInstanceActionCapability {
  operation: string;
  enabled: boolean;
  reasonCode: string | null;
  remediation: string | null;
}

export interface GatewayInstanceCapabilities {
  instanceId: string;
  deploymentId: string;
  deploymentKind: "managed" | "external";
  instanceName: string;
  enabled: boolean;
  agentEnrolled: boolean;
  agentId: string | null;
  agentName: string | null;
  agentStatus: string | null;
  agentOnline: boolean;
  runtimes: GatewayInstanceRuntimeCapability[];
  portRange: GatewayInstancePortRangeCapability;
  plugins: {
    installationEnabled: boolean;
    supported: boolean;
    writable: boolean;
    path: string | null;
  };
  certificate: {
    pushEnabled: boolean;
    agentStatus: string | null;
    serial: string | null;
    expiresAt: string | null;
    reenrollRequired: boolean;
  };
  metrics: {
    configured: boolean;
    endpoint: string | null;
    reasonCode: string | null;
  };
  actions: GatewayInstanceActionCapability[];
}

export interface GatewayInstanceEnrollmentCommand {
  command: string;
  token: string;
  expiresAt: string;
  panelUrl: string;
  serverCertificateSha256: string;
}
