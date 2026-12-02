export type ServerStatus = "active" | "disabled";

export interface ServerAgentStatus {
  status: string;
  agentVersion: string | null;
  os: string | null;
  arch: string | null;
  kernel: string | null;
  cpuCores: number;
  memoryTotalBytes: number;
  hostInstance: string | null;
  connectedAt: string | null;
  lastHeartbeatAt: string | null;
  lastError: string | null;
  reportIntervalSeconds: number;
}

export interface Server {
  id: string;
  name: string;
  hostname: string | null;
  displayAddress: string | null;
  environmentId: string | null;
  tags: string[];
  readOnly: boolean;
  filesEnabled: boolean;
  terminalEnabled: boolean;
  approvalActions: string[];
  status: ServerStatus;
  createdAt: string;
  updatedAt: string;
  agent: ServerAgentStatus | null;
}

export interface ServerListResponse {
  items: Server[];
  nextCursor: string | null;
}

export interface ServerPayload {
  name: string;
  hostname: string | null;
  displayAddress: string | null;
  environmentId: string | null;
  tags: string[];
  readOnly: boolean;
  filesEnabled: boolean;
  terminalEnabled: boolean;
  approvalActions: string[];
}

export interface UpdateServerPayload extends ServerPayload {
  status: ServerStatus;
}

export interface ServerMetricSample {
  sampledAt: string;
  cpuUsedPercent: number;
  memoryUsedBytes: number;
  memoryTotalBytes: number;
  memoryAvailableBytes: number;
  swapUsedBytes: number;
  load1: number;
  load5: number;
  load15: number;
  diskUsedPercent: ServerDiskUsage[];
  diskIoReadBytes: number;
  diskIoWriteBytes: number;
  networkRxBytes: number;
  networkTxBytes: number;
  /** 由相邻采样派生的速率，供图表直接使用。 */
  netRxBytesSec: number;
  netTxBytesSec: number;
  uptimeSeconds: number;
  processCount: number;
}

export interface ServerDiskUsage {
  mount: string;
  device: string;
  totalBytes: number;
  usedBytes: number;
  usedPercent: number;
}

export interface ServerTelemetry {
  agent: ServerAgentStatus | null;
  window: string;
  from: string;
  to: string;
  bucketSeconds: number;
  latest: ServerMetricSample | null;
  samples: ServerMetricSample[];
}

export interface ServerAgentCertificate {
  serial: string;
  previousSerial: string | null;
  issuedAt: string;
  expiresAt: string;
}

export interface ServerEnrollmentToken {
  token: string;
  expiresAt: string;
  panelUrl: string;
  serverCertificateSha256: string | null;
}

export interface ServerFileEntry {
  name: string;
  path: string;
  isDirectory: boolean;
  size: number;
  modifiedAt: string | null;
  mode: string;
}

export interface ServerFileList {
  serverId: string;
  path: string;
  entries: ServerFileEntry[];
  truncated: boolean;
}

export interface ServerFileOpResult {
  success: boolean;
  path: string;
  error: string | null;
}

export interface ServerFileTransfer {
  id: string;
  serverId: string;
  direction: string;
  path: string;
  sizeBytes: number;
  sha256: string | null;
  status: string;
  startedAt: string;
  completedAt: string | null;
  error: string | null;
}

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
}

export interface ServerCommand extends ServerCommandSummary {
  output: string | null;
  error: string | null;
}

export interface ServerContainerLogs {
  containerId: string;
  tailLines: number;
  text: string;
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
