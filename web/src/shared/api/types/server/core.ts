export type ServerStatus = "active" | "disabled";

export interface ServerCapabilityEntry {
  name: string;
  version: number;
  available: boolean;
  reasonCode: string;
  reasonDetail: string;
  factsJson: string | null;
}

export interface ServerCapabilityManifest {
  schemaVersion: number;
  revision: number;
  observedAt: string;
  capabilities: ServerCapabilityEntry[];
}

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
  capabilities: string[];
  dockerAvailable: boolean;
  dockerVersion: string | null;
  dockerApiVersion: string | null;
  dockerOs: string | null;
  capabilityManifest?: ServerCapabilityManifest | null;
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

export interface ServerDefaults {
  readOnly: boolean;
  maintenanceMode: boolean;
  filesEnabled: boolean;
  terminalEnabled: boolean;
  approvalActions: string[];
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
