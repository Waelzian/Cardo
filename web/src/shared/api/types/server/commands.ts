export interface ServerServiceInfo {
  name: string;
  displayName: string;
  status: string;
  description: string;
}

export interface ServerContainerInfo {
  id: string;
  name: string;
  image: string;
  state: string;
  status: string;
  createdAt: string;
}

export interface ServerInventory {
  serverId: string;
  online: boolean;
  collectedAt: string | null;
  services: ServerServiceInfo[];
  containers: ServerContainerInfo[];
  error: string | null;
  truncated: boolean;
}

export interface ServerCommandSummary {
  id: string;
  serverId: string;
  action: string;
  target: string;
  status: string;
  approvalRequired: boolean;
  requestedByUserId: string | null;
  requestedByName: string | null;
  requestedAt: string;
  approvedByUserId: string | null;
  approvedByName: string | null;
  approvedAt: string | null;
  startedAt: string | null;
  completedAt: string | null;
  exitCode: number | null;
  reason: string | null;
  taskId?: string | null;
}

export interface ServerCommand extends ServerCommandSummary {
  output: string | null;
  error: string | null;
}

export interface ServerContainerLogs {
  containerId: string;
  tailLines: number;
  text: string;
  truncated?: boolean;
}

export interface TerminalSession {
  id: string;
  serverId: string;
  shell: string;
  status: string;
  cols: number;
  rows: number;
  openedByUserId: string | null;
  openedByName: string | null;
  openedAt: string;
  endedAt: string | null;
  bytesRecorded: number;
  recordingSha256: string | null;
  lastError: string | null;
  closeReason: string | null;
}

export interface TerminalTicket {
  sessionId: string;
  webSocketUrl: string;
  ticket: string;
  expiresAt: string;
}
