export interface ServerTaskTarget {
  serverIds: string[] | null;
  tag: string | null;
}

export interface CreateServerTaskPayload {
  action: string;
  target: string;
  reason: string | null;
  selector: ServerTaskTarget;
  /** process.signal 等参数化动作的 JSON。 */
  parametersJson?: string | null;
}

export interface ServerTaskSummary {
  id: string;
  action: string;
  target: string;
  targetMode: string;
  targetDetail: string;
  reason: string | null;
  requestedByUserId: string | null;
  requestedByName: string | null;
  createdAt: string;
  status: string;
  total: number;
  pendingApproval: number;
  queued: number;
  running: number;
  succeeded: number;
  failed: number;
  rejected: number;
}

export interface ServerTaskItem {
  serverId: string;
  serverName: string;
  commandId: string | null;
  status: string;
  startedAt: string | null;
  completedAt: string | null;
  exitCode: number | null;
  reason: string | null;
}

export interface ServerTask {
  task: ServerTaskSummary;
  items: ServerTaskItem[];
}

export interface ServerTaskListResponse {
  items: ServerTaskSummary[];
  nextCursor: string | null;
}
