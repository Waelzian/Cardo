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
  filesRoots: string[];
  dockerAvailable: boolean;
  dockerVersion: string | null;
  dockerApiVersion: string | null;
  dockerOs: string | null;
}

export interface Server {
  id: string;
  name: string;
  hostname: string | null;
  displayAddress: string | null;
  /** 内网 / VPC 地址，同网段网关与节点互访使用。 */
  privateIp: string | null;
  /** 隧道地址（WireGuard 等），跨网络互联使用。 */
  tunnelIp: string | null;
  /** 公网地址，暴露到公网网关时使用。 */
  publicIp: string | null;
  tags: string[];
  readOnly: boolean;
  maintenanceMode: boolean;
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

/** 服务端聚合的节点状态摘要，不受分页与筛选影响。 */
export interface ServerSummary {
  total: number;
  online: number;
  offline: number;
  degraded: number;
  pendingApprovals: number;
}

export interface ServerPayload {
  name: string;
  hostname: string | null;
  displayAddress: string | null;
  privateIp: string | null;
  tunnelIp: string | null;
  publicIp: string | null;
  tags: string[];
  readOnly: boolean;
  maintenanceMode: boolean;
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
  /** 非空表示该证书已吊销，节点需要重新入网。 */
  revokedAt: string | null;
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

export interface ServerTaskTarget {
  serverIds: string[] | null;
  tag: string | null;
}

export interface CreateServerTaskPayload {
  action: string;
  target: string;
  reason: string | null;
  selector: ServerTaskTarget;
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

export interface AlertRule {
  id: string;
  name: string;
  metric: string;
  comparator: string;
  threshold: number;
  durationSeconds: number;
  scopeMode: string;
  scopeValue: string | null;
  emailEnabled: boolean;
  emailRecipients: string | null;
  webhookEnabled: boolean;
  webhookUrl: string | null;
  silenceMinutes: number;
  enabled: boolean;
  createdByUserId: string | null;
  createdByName: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface AlertRulePayload {
  name: string;
  metric: string;
  comparator: string;
  threshold: number;
  durationSeconds: number;
  scopeMode: string;
  scopeValue: string | null;
  emailEnabled: boolean;
  emailRecipients: string | null;
  webhookEnabled: boolean;
  webhookUrl: string | null;
  silenceMinutes: number;
  enabled: boolean;
}

export interface AlertEvent {
  id: string;
  ruleId: string;
  ruleName: string;
  serverId: string;
  serverName: string;
  metric: string;
  comparator: string;
  threshold: number;
  observedValue: number;
  state: string;
  startedAt: string;
  lastEvaluatedAt: string;
  resolvedAt: string | null;
  lastNotifiedAt: string | null;
  notifyError: string | null;
}

export interface AlertEventListResponse {
  items: AlertEvent[];
  nextCursor: string | null;
}

export interface ServerFileContent {
  path: string;
  content: string | null;
  sha256: string | null;
  size: number;
  truncated: boolean;
  readOnly: boolean;
  encoding: string;
  hasBom: boolean;
  crlf: boolean;
}

export interface SaveServerFileResponse {
  sha256: string;
  size: number;
}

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
