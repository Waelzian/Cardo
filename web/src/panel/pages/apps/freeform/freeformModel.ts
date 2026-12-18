import type {
  FreeformContainerSpec,
  FreeformDeploymentPayload,
  FreeformHealthCheck,
  FreeformPort,
  FreeformProcessSpec,
} from "@/shared/api/types";
import { splitCommandLine } from "@/shared/lib/commandLine";

export type FreeformPortRow = {
  portName: string;
  containerPort: string;
  hostPort: string;
  protocol: "tcp" | "udp";
};

export type FreeformVolumeRow = { name: string; containerPath: string; readOnly: boolean };
export type FreeformBindRow = { source: string; containerPath: string; readOnly: boolean };

export type FreeformState = {
  name: string;
  nodeId: string;
  runtime: "container" | "process";
  // container
  image: string;
  registryServer: string;
  registryUsername: string;
  cpus: string;
  memoryMb: string;
  restartPolicy: string;
  networkMode: string;
  readOnlyRootfs: boolean;
  postStart: string;
  preStop: string;
  // process
  artifactUrl: string;
  artifactSha: string;
  command: string;
  args: string;
  workingDir: string;
  user: string;
  dataDirs: string;
  logMode: "journal" | "file";
  logMaxSizeMB: string;
  logMaxFiles: string;
  enableOnBoot: boolean;
  killSignal: string;
  timeoutStopSeconds: string;
  restartDelaySeconds: string;
  after: string;
  requires: string;
  execReload: string;
  cpuQuota: string;
  memoryMax: string;
  memoryHigh: string;
  tasksMax: string;
  limitNOFILE: string;
  noNewPrivileges: boolean;
  protectSystem: string;
  readWritePaths: string;
  // shared
  envText: string;
  secretText: string;
  ports: FreeformPortRow[];
  volumes: FreeformVolumeRow[];
  binds: FreeformBindRow[];
  filesText: string;
  healthType: "none" | "command" | "http" | "tcp";
  healthCommand: string;
  healthUrl: string;
  healthPort: string;
  healthInterval: string;
  healthTimeout: string;
  healthRetries: string;
};

export const emptyFreeform: FreeformState = {
  name: "",
  nodeId: "",
  runtime: "container",
  image: "",
  registryServer: "",
  registryUsername: "",
  cpus: "",
  memoryMb: "",
  restartPolicy: "unless-stopped",
  networkMode: "",
  readOnlyRootfs: false,
  postStart: "",
  preStop: "",
  artifactUrl: "",
  artifactSha: "",
  command: "",
  args: "",
  workingDir: "",
  user: "",
  dataDirs: "",
  logMode: "journal",
  logMaxSizeMB: "50",
  logMaxFiles: "3",
  enableOnBoot: true,
  killSignal: "",
  timeoutStopSeconds: "20",
  restartDelaySeconds: "5",
  after: "",
  requires: "",
  execReload: "",
  cpuQuota: "",
  memoryMax: "",
  memoryHigh: "",
  tasksMax: "",
  limitNOFILE: "",
  noNewPrivileges: false,
  protectSystem: "",
  readWritePaths: "",
  envText: "",
  secretText: "",
  ports: [{ portName: "http", containerPort: "80", hostPort: "8080", protocol: "tcp" }],
  volumes: [],
  binds: [],
  filesText: "",
  healthType: "none",
  healthCommand: "",
  healthUrl: "",
  healthPort: "",
  healthInterval: "10",
  healthTimeout: "3",
  healthRetries: "3",
};

/** "KEY=VALUE" 逐行解析；忽略空行与 # 注释。 */
export function parsePairs(text: string): Record<string, string> {
  const result: Record<string, string> = {};
  for (const line of text.split(/\r?\n/)) {
    const trimmed = line.trim();
    if (trimmed.length === 0 || trimmed.startsWith("#")) {
      continue;
    }
    const index = trimmed.indexOf("=");
    if (index <= 0) {
      continue;
    }
    result[trimmed.slice(0, index).trim()] = trimmed.slice(index + 1).trim();
  }
  return result;
}

export function parseCsv(text: string): string[] {
  return splitCommandLine(text, true);
}

/** 容器文件：每行 "路径 = 内容"；不支持换行内容，保持表单可读。 */
export function parseFiles(text: string): Record<string, string> {
  const result: Record<string, string> = {};
  for (const line of text.split(/\r?\n/)) {
    const trimmed = line.trim();
    if (trimmed.length === 0 || trimmed.startsWith("#")) {
      continue;
    }
    const index = trimmed.indexOf("=");
    if (index <= 0) {
      continue;
    }
    result[trimmed.slice(0, index).trim()] = trimmed.slice(index + 1);
  }
  return result;
}

function numberOrNull(value: string): number | null {
  const parsed = Number(value);
  return Number.isFinite(parsed) && value.trim() !== "" ? parsed : null;
}

function buildHealth(state: FreeformState): FreeformHealthCheck | null {
  if (state.healthType === "none") {
    return null;
  }

  return {
    type: state.healthType,
    command: state.healthType === "command" ? parseCsv(state.healthCommand) : null,
    url: state.healthType === "http" ? state.healthUrl.trim() : null,
    port: state.healthType === "tcp" ? numberOrNull(state.healthPort) : null,
    intervalSeconds: numberOrNull(state.healthInterval) ?? 10,
    timeoutSeconds: numberOrNull(state.healthTimeout) ?? 3,
    retries: numberOrNull(state.healthRetries) ?? 3,
  };
}

export function toFreeformPayload(state: FreeformState): FreeformDeploymentPayload {
  const ports: FreeformPort[] = state.ports
    .filter((row) => row.containerPort && row.hostPort)
    .map((row) => ({
      portName: row.portName || `port-${row.containerPort}`,
      containerPort: Number(row.containerPort),
      hostPort: Number(row.hostPort),
      protocol: row.protocol,
    }));

  const container: FreeformContainerSpec | null = state.runtime === "container"
    ? {
        image: state.image.trim(),
        registryServer: state.registryServer.trim() || null,
        registryUsername: state.registryUsername.trim() || null,
        volumes: state.volumes.filter((row) => row.name && row.containerPath),
        binds: state.binds.filter((row) => row.source && row.containerPath),
        files: Object.keys(parseFiles(state.filesText)).length > 0 ? parseFiles(state.filesText) : null,
        cpus: numberOrNull(state.cpus),
        memoryBytes: state.memoryMb ? Number(state.memoryMb) * 1024 * 1024 : null,
        restartPolicy: state.restartPolicy || null,
        networkMode: state.networkMode.trim() || null,
        healthCheck: buildHealth(state),
        postStart: parseCsv(state.postStart),
        preStop: parseCsv(state.preStop),
        readOnlyRootfs: state.readOnlyRootfs,
      }
    : null;

  const process: FreeformProcessSpec | null = state.runtime === "process"
    ? {
        artifactUrl: state.artifactUrl.trim() || null,
        sha256: state.artifactSha.trim() || null,
        command: state.command.trim(),
        args: parseCsv(state.args),
        workingDir: state.workingDir.trim() || null,
        user: state.user.trim() || null,
        dataDirs: parseCsv(state.dataDirs),
        logMode: state.logMode,
        logMaxSizeMB: numberOrNull(state.logMaxSizeMB),
        logMaxFiles: numberOrNull(state.logMaxFiles),
        enableOnBoot: state.enableOnBoot,
        killSignal: state.killSignal.trim() || null,
        timeoutStopSeconds: numberOrNull(state.timeoutStopSeconds),
        restartDelaySeconds: numberOrNull(state.restartDelaySeconds),
        after: state.after.trim() || null,
        requires: state.requires.trim() || null,
        execReload: state.execReload.trim() || null,
        cpuQuota: state.cpuQuota.trim() || null,
        memoryMax: state.memoryMax.trim() || null,
        memoryHigh: state.memoryHigh.trim() || null,
        tasksMax: numberOrNull(state.tasksMax),
        limitNOFILE: numberOrNull(state.limitNOFILE),
        noNewPrivileges: state.noNewPrivileges,
        protectSystem: state.protectSystem ? (state.protectSystem as "strict" | "full" | "yes") : null,
        readWritePaths: parseCsv(state.readWritePaths),
        healthCheck: buildHealth(state),
      }
    : null;

  return {
    name: state.name.trim(),
    nodeId: state.nodeId,
    runtime: state.runtime,
    container,
    process,
    environment: parsePairs(state.envText),
    secrets: parsePairs(state.secretText),
    ports,
    placementMode: "node",
  };
}
