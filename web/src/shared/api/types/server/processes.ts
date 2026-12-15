/** 进程与监听端口快照；按需拉取，不进入时序库。 */
export interface ServerProcessInfo {
  pid: number;
  parentPid: number;
  name: string;
  user: string;
  cpuPercent: number;
  memoryBytes: number;
  command: string;
  state: string;
}

export interface ServerListenPortInfo {
  protocol: string;
  localAddress: string;
  port: number;
  state: string;
  pid: number;
  processName: string;
}

export interface ServerProcessList {
  serverId: string;
  collectedAt: string | null;
  processes: ServerProcessInfo[];
  ports: ServerListenPortInfo[];
  truncated: boolean;
}

export interface ServerServiceDetail {
  name: string;
  description: string;
  activeState: string;
  subState: string;
  unitFileState: string;
  mainPid: number;
  memoryBytes: number;
  fragmentPath: string;
}

export type ServerLogSource = "systemd" | "file" | "container";
