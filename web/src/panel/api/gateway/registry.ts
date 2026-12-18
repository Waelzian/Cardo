import { queryString, request } from "@/shared/api/http";
import type {
  DeploymentSummary,
  GatewayInstance,
  GatewayInstanceCapabilities,
  GatewayInstanceEnrollmentCommand,
  GatewayInstanceInput,
  GatewayInstanceList,
  PagedResponse,
  GatewayResourceOption,
  GatewayRegistryEntry,
  GatewayRegistrySummary,
  GatewayRegistryUpdatePayload,
} from "@/shared/api/types";

export interface PagedQuery {
  page?: number;
  pageSize?: number;
  search?: string;
}

export const registryApi = {
  list: (query: PagedQuery & { kind?: string; health?: string } = {}) =>
    request<PagedResponse<GatewayRegistryEntry>>(
      `/api/gateway/registry${queryString({ ...query })}`,
    ),
  summary: () => request<GatewayRegistrySummary>("/api/gateway/registry/summary"),
  get: (id: string) => request<GatewayRegistryEntry>(`/api/gateway/registry/${id}`),
  update: (id: string, payload: GatewayRegistryUpdatePayload) =>
    request<DeploymentSummary>(`/api/gateway/deployments/${id}/registry`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
};

export const instancesApi = {
  list: (deploymentId: string) =>
    request<GatewayInstanceList>(`/api/gateway/deployments/${deploymentId}/instances`),
  create: (deploymentId: string, payload: GatewayInstanceInput) =>
    request<GatewayInstance>(`/api/gateway/deployments/${deploymentId}/instances`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (instanceId: string, payload: GatewayInstanceInput) =>
    request<GatewayInstance>(`/api/gateway/instances/${instanceId}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  remove: (instanceId: string) =>
    request<void>(`/api/gateway/instances/${instanceId}`, { method: "DELETE" }),
  capabilities: (instanceId: string) =>
    request<GatewayInstanceCapabilities>(
      `/api/gateway/instances/${instanceId}/capabilities`,
    ),
  enrollmentCommand: (instanceId: string) =>
    request<GatewayInstanceEnrollmentCommand>(
      `/api/gateway/instances/${instanceId}/enrollment-command`,
      { method: "POST" },
    ),
  retrySidecar: (instanceId: string) =>
    request<{ triggered: boolean; message: string }>(
      `/api/gateway/instances/${instanceId}/sidecar/retry`,
      { method: "POST" },
    ),
};

export const gatewayResourcesApi = {
  list: () => request<GatewayResourceOption[]>("/api/gateway/resources"),
};
