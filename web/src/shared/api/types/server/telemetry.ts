import type { ServerAgentStatus } from "./core";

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

export interface ServerInterfacePoint {
  sampledAt: string;
  rxBytesSec: number;
  txBytesSec: number;
}

export interface ServerInterfaceSummary {
  iface: string;
  rxBytesSec: number;
  txBytesSec: number;
  rxTotalBytes: number;
  txTotalBytes: number;
  points: ServerInterfacePoint[];
}

export interface ServerInterfacesResponse {
  window: string;
  interfaces: ServerInterfaceSummary[];
}
