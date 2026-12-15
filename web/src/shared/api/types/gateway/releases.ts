import type { CompileIssue } from "./routing";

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
