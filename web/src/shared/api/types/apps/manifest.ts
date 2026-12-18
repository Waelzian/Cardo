export interface AppManifestPort {
  name: string;
  containerPort: number;
  protocol: string;
  defaultHostPort: number | null;
  defaultHostIp?: string | null;
}

export interface AppManifestParameter {
  key: string;
  label: string;
  description: string | null;
  type: "string" | "int" | "bool" | "secret";
  required: boolean;
  default: string | null;
  pattern: string | null;
}

export interface AppManifestEnv {
  name: string;
  value?: string | null;
  fromParameter?: string | null;
}

export interface AppManifestVolumeView {
  name: string;
  containerPath: string;
  readOnly: boolean;
}

export interface AppManifestFileView {
  path: string;
  content: string;
  mode: number;
}

export interface AppManifestResourcesView {
  cpus?: number | null;
  memoryBytes?: number | null;
}

export interface AppManifestHealthCheckView {
  type?: string;
  command?: string[];
  url?: string | null;
  port?: number | null;
  intervalSeconds?: number;
  timeoutSeconds?: number;
  retries?: number;
  startPeriodSeconds?: number;
}

export interface AppManifestProcessFileView {
  path: string;
  content: string;
  mode: number;
}

export interface AppManifestProcessView {
  name: string;
  artifactUrl?: string | null;
  sha256?: string | null;
  command?: string;
  args?: string[];
  workingDir?: string | null;
  user?: string | null;
  env?: AppManifestEnv[];
  files?: AppManifestProcessFileView[];
  ports: AppManifestPort[];
  restartPolicy?: string;
  healthCheck?: AppManifestHealthCheckView | null;
}

export interface AppManifestView {
  apiVersion: string;
  kind: string;
  metadata: {
    slug: string;
    name: string;
    version: string;
    description: string | null;
    system: boolean;
    vendor?: string | null;
    iconUrl?: string | null;
  };
  spec: {
    runtime?: "container" | "process";
    containers: Array<{
      name: string;
      image: string;
      command?: string[];
      args?: string[];
      env?: AppManifestEnv[];
      ports: AppManifestPort[];
      volumes: AppManifestVolumeView[];
      files?: AppManifestFileView[];
      resources?: AppManifestResourcesView | null;
      healthCheck?: AppManifestHealthCheckView | null;
    }>;
    processes?: AppManifestProcessView[];
    parameters: AppManifestParameter[];
    dependsOn: string[];
    constraints: { os: string; arch: string[]; tags: string[] };
    hooks?: { postStart?: string[]; preStop?: string[] };
  };
}
