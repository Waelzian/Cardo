import { queryString, request } from "@/shared/api/http";
import type {
  ClientDetail,
  ClientListResponse,
  ClientWritePayload,
  CreateClientPayload,
  CreateClientResponse,
  CreateClientSecretResponse,
  CreateResourcePayload,
  ResourceDetail,
  ResourceSummary,
  ResourceWritePayload,
  ScopeInfo,
  SigningKeyInfo,
} from "@/shared/api/types";

export interface ClientListQuery {
  search?: string;
  type?: string;
  enabled?: boolean;
  page?: number;
  pageSize?: number;
}

export const clientsApi = {
  list: (query: ClientListQuery = {}) =>
    request<ClientListResponse>(`/api/identity/clients${queryString({ ...query })}`),

  get: (id: string) => request<ClientDetail>(`/api/identity/clients/${id}`),

  create: (payload: CreateClientPayload) =>
    request<CreateClientResponse>("/api/identity/clients", {
      method: "POST",
      body: JSON.stringify(payload),
    }),

  update: (id: string, payload: ClientWritePayload) =>
    request<ClientDetail>(`/api/identity/clients/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  remove: (id: string) => request<void>(`/api/identity/clients/${id}`, { method: "DELETE" }),

  createSecret: (id: string) =>
    request<CreateClientSecretResponse>(`/api/identity/clients/${id}/secrets`, {
      method: "POST",
    }),

  revokeSecret: (id: string, secretId: string) =>
    request<void>(`/api/identity/clients/${id}/secrets/${secretId}`, { method: "DELETE" }),
};

export const resourcesApi = {
  list: () => request<ResourceSummary[]>("/api/identity/resources"),

  get: (id: string) => request<ResourceDetail>(`/api/identity/resources/${id}`),

  create: (payload: CreateResourcePayload) =>
    request<ResourceDetail>("/api/identity/resources", {
      method: "POST",
      body: JSON.stringify(payload),
    }),

  update: (id: string, payload: ResourceWritePayload) =>
    request<ResourceDetail>(`/api/identity/resources/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  remove: (id: string) => request<void>(`/api/identity/resources/${id}`, { method: "DELETE" }),

  scopes: (id: string) => request<ScopeInfo[]>(`/api/identity/resources/${id}/scopes`),

  createScope: (id: string, name: string, displayName: string, description: string | null) =>
    request<ScopeInfo>(`/api/identity/resources/${id}/scopes`, {
      method: "POST",
      body: JSON.stringify({ name, displayName, description }),
    }),

  platformScopes: () => request<ScopeInfo[]>("/api/identity/resources/platform-scopes"),
};

export const scopesApi = {
  list: () => request<ScopeInfo[]>("/api/identity/scopes"),

  update: (id: string, displayName: string, description: string | null) =>
    request<ScopeInfo>(`/api/identity/scopes/${id}`, {
      method: "PUT",
      body: JSON.stringify({ displayName, description }),
    }),

  remove: (id: string) => request<void>(`/api/identity/scopes/${id}`, { method: "DELETE" }),
};

export const signingKeysApi = {
  list: () => request<SigningKeyInfo[]>("/api/identity/signing-keys"),

  rotate: () => request<SigningKeyInfo>("/api/identity/signing-keys/rotate", { method: "POST" }),
};
