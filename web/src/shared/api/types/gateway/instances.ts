export type GatewayInstanceRole = "primary" | "member";

export type GatewayAgentMode = "external" | "sidecar" | "none";

export interface GatewayEndpoint {
  id: string;
  role: "admin" | "metrics" | "http" | "https" | "tcp" | "udp";
  scheme: "http" | "https" | "tcp" | "udp";
  host: string;
  port: number;
  path: string;
  scope: "loopback" | "internal" | "public";
  source: "declared" | "observed" | "legacy";
  tlsVerify: boolean;
  enabled: boolean;
}

export interface GatewayEndpointInput {
  role: GatewayEndpoint["role"];
  scheme: GatewayEndpoint["scheme"];
  host: string;
  port: number;
  path?: string;
  scope?: GatewayEndpoint["scope"];
  tlsVerify?: boolean;
  enabled?: boolean;
}

export interface GatewayInstance {
  id: string;
  deploymentId: string;
  name: string;
  role: GatewayInstanceRole;
  enabled: boolean;
  agentMode: GatewayAgentMode;
  agentId: string | null;
  hostNodeId: string | null;
  runtimeProvider: string | null;
  runtimeResourceRef: string | null;
  runtimeConfigHash: string | null;
  runtimeValidationError: string | null;
  streamPortRangeSource: string | null;
  runtimeLimits: string;
  observedPortMappings: string;
  streamPortRangeStart: number | null;
  streamPortRangeEnd: number | null;
  apisixVersion: string | null;
  lastHealthStatus: string;
  lastHealthError: string | null;
  lastHealthAt: string | null;
  observedAt: string | null;
  endpoints: GatewayEndpoint[];
}

export interface GatewayInstanceInput {
  name: string;
  role?: GatewayInstanceRole;
  enabled?: boolean;
  agentMode?: GatewayAgentMode;
  runtimeProvider?: string | null;
  runtimeResourceRef?: string | null;
  streamPortRangeStart?: number | null;
  streamPortRangeEnd?: number | null;
  clearStreamPortRange?: boolean;
  endpoints?: GatewayEndpointInput[];
}

export interface GatewayInstanceList {
  deploymentId: string;
  items: GatewayInstance[];
}

export interface GatewayInstanceRuntimeCapability {
  kind: string;
  available: boolean;
  reasonCode: string | null;
  engineName: string | null;
  engineVersion: string | null;
  running: boolean;
  image: string | null;
  resourceRef: string | null;
  configPath: string | null;
  pluginsPath: string | null;
  configWritable: boolean;
  pluginsWritable: boolean;
  operations: string[];
}

export interface GatewayInstancePortRangeCapability {
  start: number | null;
  end: number | null;
  source: string | null;
  validationError: string | null;
  observedMappings: Array<{
    containerPort: number;
    hostIp: string | null;
    hostPort: number;
    protocol: string;
  }>;
}

export interface GatewayInstanceActionCapability {
  operation: string;
  enabled: boolean;
  reasonCode: string | null;
  remediation: string | null;
}

export interface GatewayInstanceCapabilities {
  instanceId: string;
  deploymentId: string;
  deploymentKind: "managed" | "external";
  instanceName: string;
  enabled: boolean;
  agentEnrolled: boolean;
  agentId: string | null;
  agentName: string | null;
  agentStatus: string | null;
  agentOnline: boolean;
  observedAt: string | null;
  agentLastSeenAt: string | null;
  stale: boolean;
  manifestError: string | null;
  runtimes: GatewayInstanceRuntimeCapability[];
  portRange: GatewayInstancePortRangeCapability;
  plugins: {
    installationEnabled: boolean;
    supported: boolean;
    writable: boolean;
    path: string | null;
  };
  certificate: {
    pushEnabled: boolean;
    agentStatus: string | null;
    serial: string | null;
    expiresAt: string | null;
    reenrollRequired: boolean;
  };
  metrics: {
    configured: boolean;
    endpoint: string | null;
    reasonCode: string | null;
  };
  actions: GatewayInstanceActionCapability[];
}

export interface GatewayInstanceEnrollmentCommand {
  command: string;
  token: string;
  expiresAt: string;
  panelUrl: string;
  serverCertificateSha256: string;
}
