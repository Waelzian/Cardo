export interface DriftItem {
  kind: string;
  resourceId: string;
  type: string;
  expectedHash: string | null;
  observedHash: string | null;
  modifiedIndex: number | null;
  environmentId?: string | null;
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
