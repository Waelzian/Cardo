import { request } from "@/shared/api/http";
import type {
  GatewayAgentInfo,
  AgentEnrollmentToken,
  StreamProfile,
  StreamListener,
} from "@/shared/api/types";

export const gatewayAgentsApi = {
  list: (deploymentId: string) =>
    request<{ deploymentId: string; items: GatewayAgentInfo[] }>(
      `/api/gateway/deployments/${deploymentId}/agents`,
    ),
  get: (id: string) => request<GatewayAgentInfo>(`/api/gateway/agents/${id}`),
  drain: (id: string) =>
    request<void>(`/api/gateway/agents/${id}/drain`, { method: "POST" }),
  revoke: (id: string) =>
    request<void>(`/api/gateway/agents/${id}`, { method: "DELETE" }),
  createEnrollmentToken: (deploymentId: string, instanceId?: string) =>
    request<AgentEnrollmentToken>(
      `/api/gateway/deployments/${deploymentId}/agents/enrollment-tokens`,
      {
        method: "POST",
        body: JSON.stringify({ instanceId: instanceId ?? null }),
      },
    ),
  enrollmentInfo: () =>
    request<{ panelUrl: string; serverCertificateSha256: string; serverCertificatePem: string | null }>(
      "/api/gateway/agents/enrollment-info",
    ),
};

export const streamProfileApi = {
  get: (deploymentId: string) =>
    request<StreamProfile>(`/api/gateway/deployments/${deploymentId}/stream-profile`),
  update: (deploymentId: string, listeners: StreamListener[], version: string | null) =>
    request<StreamProfile>(`/api/gateway/deployments/${deploymentId}/stream-profile`, {
      method: "PUT",
      body: JSON.stringify({ listeners, version }),
    }),
  apply: (deploymentId: string) =>
    request<{ deploymentId: string; revision: number; status: string; commandIds: string[] }>(
      `/api/gateway/deployments/${deploymentId}/stream-profile/apply`,
      { method: "POST" },
    ),
  rollback: (deploymentId: string) =>
    request<{ deploymentId: string; revision: number; status: string; commandIds: string[] }>(
      `/api/gateway/deployments/${deploymentId}/stream-profile/rollback`,
      { method: "POST" },
    ),
  import: (deploymentId: string) =>
    request<StreamProfile>(`/api/gateway/deployments/${deploymentId}/stream-profile/import`, {
      method: "POST",
    }),
  bundleUrl: (deploymentId: string) =>
    `/api/gateway/deployments/${deploymentId}/stream-profile/bundle`,
};
