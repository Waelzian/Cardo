import { queryString, request } from "@/shared/api/http";
import type {
  ConsumerCredential,
  CreatedConsumerCredential,
  GatewayConsumer,
  GatewayConsumerGroup,
  GlobalPlugins,
  PagedResponse,
  PluginMetadataItem,
  PluginMetadataList,
} from "@/shared/api/types";
import type { PagedQuery } from "./registry";

export interface CreateConsumerPayload {
  username: string;
  displayName: string;
  enabled: boolean;
  consumerGroupId: string | null;
}

export interface UpdateConsumerPayload {
  displayName: string;
  enabled: boolean;
  consumerGroupId: string | null;
  version: string;
}

export interface CredentialPayload {
  type: string;
  name: string | null;
  config: Record<string, unknown> | null;
  key?: string | null;
  expiresAt: string | null;
}

export interface ConsumerGroupPayload {
  name: string;
  description: string | null;
  plugins: Record<string, unknown>;
  clearPluginSecrets?: string[];
  enabled: boolean;
}

export interface GlobalPluginsPayload {
  plugins: Record<string, unknown>;
  clearPluginSecrets?: string[];
  version: string | null;
}

export const consumersApi = {
  list: (deploymentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<GatewayConsumer>>(
      `/api/gateway/deployments/${deploymentId}/consumers${queryString({ ...query })}`,
    ),
  get: (id: string) => request<GatewayConsumer>(`/api/gateway/consumers/${id}`),
  create: (deploymentId: string, payload: CreateConsumerPayload) =>
    request<GatewayConsumer>(`/api/gateway/deployments/${deploymentId}/consumers`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: UpdateConsumerPayload) =>
    request<GatewayConsumer>(`/api/gateway/consumers/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  remove: (id: string) => request<void>(`/api/gateway/consumers/${id}`, { method: "DELETE" }),
  credentials: (id: string) =>
    request<ConsumerCredential[]>(`/api/gateway/consumers/${id}/credentials`),
  createCredential: (id: string, payload: CredentialPayload) =>
    request<CreatedConsumerCredential>(`/api/gateway/consumers/${id}/credentials`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  revokeCredential: (credentialId: string) =>
    request<ConsumerCredential>(`/api/gateway/consumer-credentials/${credentialId}`, {
      method: "DELETE",
    }),
};

export const consumerGroupsApi = {
  list: (deploymentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<GatewayConsumerGroup>>(
      `/api/gateway/deployments/${deploymentId}/consumer-groups${queryString({ ...query })}`,
    ),
  get: (id: string) => request<GatewayConsumerGroup>(`/api/gateway/consumer-groups/${id}`),
  create: (deploymentId: string, payload: ConsumerGroupPayload) =>
    request<GatewayConsumerGroup>(`/api/gateway/deployments/${deploymentId}/consumer-groups`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: ConsumerGroupPayload & { version: string }) => {
    const { version, ...group } = payload;
    return request<GatewayConsumerGroup>(`/api/gateway/consumer-groups/${id}`, {
      method: "PUT",
      body: JSON.stringify({ group, version }),
    });
  },
  remove: (id: string) =>
    request<void>(`/api/gateway/consumer-groups/${id}`, { method: "DELETE" }),
};

export const globalPluginsApi = {
  get: (deploymentId: string) =>
    request<GlobalPlugins>(`/api/gateway/deployments/${deploymentId}/global-plugins`),
  save: (deploymentId: string, payload: GlobalPluginsPayload) =>
    request<GlobalPlugins>(`/api/gateway/deployments/${deploymentId}/global-plugins`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
};

export const pluginMetadataApi = {
  list: (deploymentId: string) =>
    request<PluginMetadataList>(`/api/gateway/deployments/${deploymentId}/plugin-metadata`),
  save: (
    deploymentId: string,
    plugin: string,
    payload: { values: Record<string, unknown>; version: string | null },
  ) =>
    request<PluginMetadataItem>(
      `/api/gateway/deployments/${deploymentId}/plugin-metadata/${encodeURIComponent(plugin)}`,
      { method: "PUT", body: JSON.stringify(payload) },
    ),
  remove: (deploymentId: string, plugin: string) =>
    request<void>(
      `/api/gateway/deployments/${deploymentId}/plugin-metadata/${encodeURIComponent(plugin)}`,
      { method: "DELETE" },
    ),
};
