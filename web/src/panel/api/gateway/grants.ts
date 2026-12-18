import { request } from "@/shared/api/http";

export interface GatewayGrantSummary {
  id: string;
  deploymentId: string;
  environmentId: string;
  projectSlug: string;
  projectName: string;
  environmentSlug: string;
  environmentName: string;
  environmentTier: string;
  allowedHostnames: string[];
  allowedPathPrefixes: string[];
  allowStreamRoutes: boolean;
  allowNativeResources: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface UpsertGatewayGrantPayload {
  allowedHostnames: string[];
  allowedPathPrefixes: string[] | null;
  allowStreamRoutes: boolean;
  allowNativeResources: boolean;
}

export const gatewayGrantsApi = {
  list: (deploymentId: string) =>
    request<GatewayGrantSummary[]>(`/api/gateway/deployments/${deploymentId}/grants`),

  upsert: (deploymentId: string, environmentId: string, payload: UpsertGatewayGrantPayload) =>
    request<GatewayGrantSummary>(`/api/gateway/deployments/${deploymentId}/grants/${environmentId}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  remove: (deploymentId: string, environmentId: string) =>
    request<void>(`/api/gateway/deployments/${deploymentId}/grants/${environmentId}`, {
      method: "DELETE",
    }),
};
