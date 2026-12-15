export interface AgentRelease {
  id: string;
  version: string;
  platform: string;
  arch: string;
  sha256: string;
  sizeBytes: number;
  fileName: string;
  createdByName: string | null;
  createdAt: string;
}

export interface AgentUpdateTarget {
  serverId: string;
  serverName: string;
  stage: number;
  status: string;
  error: string | null;
  startedAt: string | null;
  completedAt: string | null;
}

export interface AgentUpdateJob {
  id: string;
  releaseId: string;
  version: string;
  platform: string;
  arch: string;
  scopeMode: string;
  scopeValue: string | null;
  status: string;
  stage: number;
  createdByName: string | null;
  createdAt: string;
  targets: AgentUpdateTarget[];
}

export interface AgentUpdateJobListResponse {
  items: AgentUpdateJob[];
  nextCursor: string | null;
}

export interface AgentUpdateJobPayload {
  releaseId: string;
  scopeMode: string;
  scopeValue: string | null;
  serverIds: string[] | null;
}
