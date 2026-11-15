import { request } from './http';
import type {
  ClientDetail,
  ClientListResponse,
  CreateClientRequest,
  CreateClientResponse,
  CreateClientSecretResponse,
  UpdateClientRequest,
} from './types';

export interface ClientListQuery {
  search?: string;
  type?: string;
  enabled?: boolean;
  page?: number;
  pageSize?: number;
}

export const clientsApi = {
  list: (query: ClientListQuery = {}) => {
    const params = new URLSearchParams();
    if (query.search) params.set('search', query.search);
    if (query.type) params.set('type', query.type);
    if (query.enabled !== undefined) params.set('enabled', String(query.enabled));
    params.set('page', String(query.page ?? 1));
    params.set('pageSize', String(query.pageSize ?? 20));
    return request<ClientListResponse>(`/api/clients?${params.toString()}`);
  },

  get: (id: string) => request<ClientDetail>(`/api/clients/${id}`),

  create: (payload: CreateClientRequest) =>
    request<CreateClientResponse>('/api/clients', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),

  update: (id: string, payload: UpdateClientRequest) =>
    request<ClientDetail>(`/api/clients/${id}`, {
      method: 'PUT',
      body: JSON.stringify(payload),
    }),

  remove: (id: string) => request<void>(`/api/clients/${id}`, { method: 'DELETE' }),

  createSecret: (id: string) =>
    request<CreateClientSecretResponse>(`/api/clients/${id}/secrets`, { method: 'POST' }),

  revokeSecret: (id: string, secretId: string) =>
    request<void>(`/api/clients/${id}/secrets/${secretId}`, { method: 'DELETE' }),
};
