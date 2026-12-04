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
  environmentId: string | null;
  environmentName: string | null;
  online: boolean;
  maintenanceMode: boolean;
  os: string | null;
  arch: string | null;
  cpuCores: number;
  memoryBytes: number;
  dockerAvailable: boolean;
  dockerVersion: string | null;
  appDeployCapable: boolean;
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

export interface AppManifestView {
  apiVersion: string;
  kind: string;
  metadata: {
    slug: string;
    name: string;
    version: string;
    description: string | null;
    system: boolean;
  };
  spec: {
    containers: Array<{
      name: string;
      image: string;
      ports: AppManifestPort[];
      volumes: Array<{ name: string; containerPath: string; readOnly: boolean }>;
    }>;
    parameters: AppManifestParameter[];
    dependsOn: string[];
    constraints: { os: string; arch: string[]; tags: string[] };
  };
}
