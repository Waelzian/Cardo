// ---- 容器工作台（Batch 3）----
export interface ServerImageSummary {
  id: string;
  tags: string[];
  size: number;
  createdAt: number;
  labels: Record<string, string> | null;
  containers: number;
}

export interface ServerVolumeSummary {
  name: string;
  driver: string;
  mountpoint: string;
  createdAt: string | null;
  refCount: number;
  usedBy: string[];
}

export interface ServerNetworkContainer {
  id: string;
  name: string;
  ipv4: string;
}

export interface ServerNetworkSummary {
  id: string;
  name: string;
  driver: string;
  scope: string;
  internal: boolean;
  subnet: string;
  gateway: string;
  containers: ServerNetworkContainer[];
}

export interface ServerContainerPortView {
  containerPort: number;
  hostPort: number;
  hostIp: string | null;
  protocol: string;
}

export interface ServerContainerSummary {
  id: string;
  name: string;
  image: string;
  command: string;
  created: number;
  state: string;
  status: string;
  health: string | null;
  ports: ServerContainerPortView[];
  labels: Record<string, string> | null;
  stack: string | null;
  service: string | null;
}

export interface ServerContainerMountDetail {
  type: string;
  source: string;
  destination: string;
  readOnly: boolean;
}

export interface ServerContainerDetail {
  id: string;
  name: string;
  image: string;
  imageId: string | null;
  state: string;
  status: string | null;
  health: string | null;
  restartCount: number;
  createdAt: number;
  startedAt: number;
  finishedAt: number;
  exitCode: number;
  command: string | null;
  args: string[] | null;
  entrypoint: string[] | null;
  workingDir: string | null;
  user: string | null;
  env: string[];
  labels: Record<string, string> | null;
  ports: ServerContainerPortView[];
  mounts: ServerContainerMountDetail[];
  networks: string[];
  restartPolicy: string | null;
  networkMode: string | null;
  cpuQuota: number | null;
  memoryLimit: number | null;
  logPath: string | null;
}

export interface ServerContainerStats {
  cpuPercent: number;
  memoryUsage: number;
  memoryLimit: number;
  memoryPercent: number;
  networkRx: number;
  networkTx: number;
  blockRead: number;
  blockWrite: number;
  pids: number;
  sampledAt: number;
}

export interface ServerStackContainer {
  id: string;
  name: string;
  state: string;
  health: string | null;
  image: string;
  service: string;
}

export interface ServerStackService {
  name: string;
  image: string;
  containers: ServerStackContainer[];
}

export interface ServerStackSummary {
  name: string;
  services: ServerStackService[];
  containers: ServerStackContainer[];
  running: number;
  total: number;
}

export interface ServerContainerOperationResult {
  message: string;
  deleted: string[] | null;
}

export interface PullServerImagePayload {
  reference: string;
  registryServer?: string | null;
  username?: string | null;
  password?: string | null;
}

export interface CreateServerVolumePayload {
  name: string;
  driver?: string | null;
}

export interface CreateServerNetworkPayload {
  name: string;
  driver?: string | null;
  subnet?: string | null;
  gateway?: string | null;
  internal?: boolean;
}

export interface DeployServerStackPayload {
  yaml: string;
  purgeVolumes?: boolean;
  registryServer?: string | null;
  username?: string | null;
  password?: string | null;
}

export interface ValidateServerStackResult {
  warnings: string[];
}
