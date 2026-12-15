export interface GatewayAgentInfo {
  id: string;
  deploymentId: string;
  name: string;
  status: string;
  agentVersion: string | null;
  os: string | null;
  arch: string | null;
  capabilities: string;
  certificateSerial: string | null;
  certificateExpiresAt: string | null;
  lastSeenAt: string | null;
  online: boolean;
  lastError: string | null;
  enrolledAt: string;
  revokedAt: string | null;
  instanceId: string | null;
  instanceName: string | null;
  lastErrorCode: string | null;
  lastErrorAt: string | null;
  reenrollRequired: boolean;
}

export interface AgentEnrollmentToken {
  token: string;
  expiresAt: string;
  panelUrl: string;
  serverCertificateSha256: string;
}

export interface StreamListener {
  protocol: "tcp" | "udp";
  port: number;
  tls: boolean;
  tlsPassthrough: boolean;
}

export interface StreamProfile {
  deploymentId: string;
  listeners: StreamListener[];
  revision: number;
  status: string;
  appliedRevision: number | null;
  appliedAt: string | null;
  lastError: string | null;
  version: string | null;
}
