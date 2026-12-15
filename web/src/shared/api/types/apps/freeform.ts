// ---- 自由部署与网关暴露（Batch 3）----
export interface FreeformPort {
  portName: string;
  containerPort: number;
  hostPort: number;
  protocol: "tcp" | "udp";
}

export interface FreeformHealthCheck {
  type: "command" | "http" | "tcp";
  command?: string[] | null;
  url?: string | null;
  port?: number | null;
  intervalSeconds?: number;
  timeoutSeconds?: number;
  retries?: number;
}

export interface FreeformContainerSpec {
  image: string;
  registryServer?: string | null;
  registryUsername?: string | null;
  volumes?: { name: string; containerPath: string; readOnly: boolean }[] | null;
  binds?: { source: string; containerPath: string; readOnly: boolean }[] | null;
  files?: Record<string, string> | null;
  cpus?: number | null;
  memoryBytes?: number | null;
  restartPolicy?: string | null;
  networkMode?: string | null;
  healthCheck?: FreeformHealthCheck | null;
  postStart?: string[] | null;
  preStop?: string[] | null;
  readOnlyRootfs?: boolean;
}

export interface FreeformProcessSpec {
  artifactUrl?: string | null;
  sha256?: string | null;
  command: string;
  args?: string[] | null;
  workingDir?: string | null;
  user?: string | null;
  dataDirs?: string[] | null;
  logMode?: "journal" | "file";
  logMaxSizeMB?: number | null;
  logMaxFiles?: number | null;
  enableOnBoot?: boolean;
  killSignal?: string | null;
  timeoutStopSeconds?: number | null;
  restartDelaySeconds?: number | null;
  after?: string | null;
  requires?: string | null;
  execReload?: string | null;
  cpuQuota?: string | null;
  memoryMax?: string | null;
  memoryHigh?: string | null;
  tasksMax?: number | null;
  limitNOFILE?: number | null;
  noNewPrivileges?: boolean;
  protectSystem?: "strict" | "full" | "yes" | null;
  readWritePaths?: string[] | null;
  healthCheck?: FreeformHealthCheck | null;
  artifacts?: { arch: string; url: string; sha256: string }[] | null;
}

export interface FreeformDeploymentPayload {
  name: string;
  nodeId: string;
  runtime: "container" | "process";
  container?: FreeformContainerSpec | null;
  process?: FreeformProcessSpec | null;
  environment?: Record<string, string> | null;
  secrets?: Record<string, string> | null;
  ports?: FreeformPort[] | null;
  placementMode?: string;
  config?: Record<string, string> | null;
}

export interface FreeformDeploymentResult {
  deploymentId: string;
  packageId: string;
  packageSlug: string;
  packageVersion: string;
  manifest: string;
}
