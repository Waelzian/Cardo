export interface AppPortRequest {
  containerName: string;
  portName: string;
  hostPort: number;
  hostIp?: string | null;
}

export interface AppContainerResourceOverride {
  containerName: string;
  cpus?: number | null;
  memoryBytes?: number | null;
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
  resources?: AppContainerResourceOverride[] | null;
}

export interface AppOperationPayload {
  action: string;
  packageVersionId?: string | null;
  targetRevisionId?: string | null;
  config?: Record<string, string> | null;
  secrets?: Record<string, string> | null;
  ports?: AppPortRequest[] | null;
  purgeVolumes?: boolean;
  resources?: AppContainerResourceOverride[] | null;
}

export interface AppDeploymentPortSummary {
  containerName: string;
  portName: string;
  protocol: string;
  hostPort: number;
  containerPort: number;
  hostIp?: string | null;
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
  resources?: AppContainerResourceOverride[] | null;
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
