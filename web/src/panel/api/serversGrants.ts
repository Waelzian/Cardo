import { request } from "@/shared/api/http";

export interface NodeGrantSummary {
  id: string;
  nodeId: string;
  environmentId: string;
  projectSlug: string;
  projectName: string;
  environmentSlug: string;
  environmentName: string;
  environmentTier: string;
  allowHostNetwork: boolean;
  allowProcessApps: boolean;
  allowedBindPaths: string[];
  maxDeployments: number | null;
  maxCpuCores: number | null;
  maxMemoryBytes: number | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface UpsertNodeGrantPayload {
  allowHostNetwork: boolean;
  allowProcessApps: boolean;
  allowedBindPaths: string[] | null;
  maxDeployments: number | null;
  maxCpuCores: number | null;
  maxMemoryBytes: number | null;
}

export const nodeGrantsApi = {
  list: (nodeId: string) =>
    request<NodeGrantSummary[]>(`/api/servers/${nodeId}/grants`),

  upsert: (nodeId: string, environmentId: string, payload: UpsertNodeGrantPayload) =>
    request<NodeGrantSummary>(`/api/servers/${nodeId}/grants/${environmentId}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  remove: (nodeId: string, environmentId: string) =>
    request<void>(`/api/servers/${nodeId}/grants/${environmentId}`, {
      method: "DELETE",
    }),
};
