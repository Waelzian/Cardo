import { ApiError, queryString, requestText, request } from "@/shared/api/http";
import type {
  CloneResult,
  DeploymentDetail,
  DeploymentProbe,
  DeploymentSummary,
  NetworkProbeResult,
  PagedResponse,
  CredentialRotation,
  ObservedResourceList,
  ObservedResourceDetail,
  CapabilityProfile,
  UpgradeCheck,
  RestorePreview,
  RestoreResult,
  DeclarativeImportResult,
  DeclarativeSecretInput,
} from "@/shared/api/types";
import type { PagedQuery } from "./registry";

export interface DeploymentPayload {
  name: string;
  adminUrl: string;
  dataPlaneUrl: string | null;
  regionLabel: string | null;
  longitude: number | null;
  latitude: number | null;
  sortOrder: number;
  autoReconcileEnabled?: boolean;
  autoReconcileCooldownMinutes?: number;
  /** 宿主节点；更新时省略表示保持原关联。 */
  hostNodeId?: string | null;
  /** 显式解绑宿主节点；为 true 时忽略 hostNodeId。 */
  clearHostNode?: boolean;
}

export interface BlocklistResult {
  added: boolean;
  ip: string;
  blacklistCount: number;
  requiresPublish: boolean;
}

export interface DeploymentInitialInstancePayload {
  name?: string | null;
  agentMode?: "external" | "sidecar" | "none";
  runtimeProvider?: string | null;
  runtimeResourceRef?: string | null;
  streamPortRangeStart?: number | null;
  streamPortRangeEnd?: number | null;
  endpoints?: Array<{
    role: "admin" | "metrics" | "http" | "https" | "tcp" | "udp";
    scheme: "http" | "https" | "tcp" | "udp";
    host: string;
    port: number;
    path?: string;
    scope?: "loopback" | "internal" | "public";
    tlsVerify?: boolean;
    enabled?: boolean;
  }>;
}

export interface DeploymentCreatePayload extends DeploymentPayload {
  adminKey: string;
  viewerKey: string;
  kind?: "managed" | "external";
  certificatePushEnabled?: boolean;
  cardoAuthVersion?: string | null;
  identityMode?: "cardo" | "native" | "hybrid";
  initialInstance?: DeploymentInitialInstancePayload;
}

export const deploymentsApi = {
  list: (query: PagedQuery = {}) =>
    request<PagedResponse<DeploymentSummary>>(
      `/api/gateway/deployments${queryString({ ...query })}`,
    ),
  get: (id: string) => request<DeploymentDetail>(`/api/gateway/deployments/${id}`),
  /** 按应用商店部署查找自动注册的网关；未注册时返回 null。 */
  bySourceApp: async (appDeploymentId: string): Promise<DeploymentSummary | null> => {
    try {
      return await request<DeploymentSummary>(
        `/api/gateway/deployments/by-source-app/${encodeURIComponent(appDeploymentId)}`,
      );
    } catch (error) {
      if (error instanceof ApiError && error.status === 404) {
        return null;
      }
      throw error;
    }
  },
  create: (payload: DeploymentCreatePayload) =>
    request<DeploymentSummary>("/api/gateway/deployments", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: DeploymentPayload & { version: string }) =>
    request<DeploymentSummary>(`/api/gateway/deployments/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  blockIp: (id: string, ip: string) =>
    request<BlocklistResult>(`/api/gateway/deployments/${id}/blocklist`, {
      method: "POST",
      body: JSON.stringify({ ip }),
    }),
  remove: (id: string) =>
    request<void>(`/api/gateway/deployments/${id}`, { method: "DELETE" }),
  offline: (id: string) =>
    request<void>(`/api/gateway/deployments/${id}/offline`, { method: "POST" }),
  credentials: (id: string, payload: { adminKey: string; viewerKey: string; verify?: boolean }) =>
    request<CredentialRotation>(`/api/gateway/deployments/${id}/credentials`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  probe: (id: string) =>
    request<DeploymentProbe>(`/api/gateway/deployments/${id}/probe`, { method: "POST" }),
  probeTarget: (id: string, payload: { host: string; port: number; timeoutMs?: number }) =>
    request<NetworkProbeResult>(`/api/gateway/deployments/${id}/probe-target`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  clone: (id: string, targetDeploymentId: string) =>
    request<CloneResult>(`/api/gateway/deployments/${id}/clone`, {
      method: "POST",
      body: JSON.stringify({ targetDeploymentId }),
    }),
  updateIdentityMode: (id: string, payload: { mode: string; version: string }) =>
    request<DeploymentSummary>(`/api/gateway/deployments/${id}/identity-mode`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  resources: (id: string, query: PagedQuery & { kind?: string; managed?: boolean } = {}) =>
    request<ObservedResourceList>(
      `/api/gateway/deployments/${id}/resources${queryString({ ...query })}`,
    ),
  resource: (id: string, kind: string, resourceId: string) =>
    request<ObservedResourceDetail>(
      `/api/gateway/deployments/${id}/resources/${encodeURIComponent(kind)}/${encodeURIComponent(resourceId)}`,
    ),
  refreshResources: (id: string) =>
    request<{ count: number; refreshedAt: string }>(
      `/api/gateway/deployments/${id}/resources/refresh`,
      { method: "POST" },
    ),
  capabilities: (id: string) =>
    request<CapabilityProfile>(`/api/gateway/deployments/${id}/capabilities`),
  upgradeCheck: (id: string) =>
    request<UpgradeCheck>(`/api/gateway/deployments/${id}/upgrade-check`),
  exportBackup: (id: string) =>
    request<Record<string, unknown>>(`/api/gateway/deployments/${id}/backup`),
  restore: (payload: {
    backup: string;
    name: string;
    adminUrl: string;
    dataPlaneUrl: string | null;
    adminKey: string;
    viewerKey: string;
    dryRun: boolean;
  }) =>
    request<RestorePreview | RestoreResult>("/api/gateway/deployments/restore", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  exportDeclarative: (
    id: string,
    format: "json" | "yaml",
    source: "target" | "applied",
    allowUnconverged: boolean,
  ) =>
    requestText(
      `/api/gateway/deployments/${id}/export${queryString({
        format,
        source,
        allowUnconverged,
      })}`,
    ),
  importDeclarative: (
    id: string,
    payload: {
      document: string;
      dryRun: boolean;
      mode: "validate" | "adopt-native";
      secrets?: DeclarativeSecretInput[];
      allowUnconverged?: boolean;
      overwriteNative?: boolean;
    },
  ) =>
    request<DeclarativeImportResult>(`/api/gateway/deployments/${id}/import`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
};
