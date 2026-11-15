import { request } from './http';
import type {
  CreateResourceRequest,
  CreateScopeRequest,
  ResourceDetail,
  ResourceSummary,
  ScopeInfo,
  UpdateResourceRequest,
  UpdateScopeRequest,
} from './types';

export const resourcesApi = {
  list: () => request<ResourceSummary[]>('/api/resources'),
  get: (id: string) => request<ResourceDetail>(`/api/resources/${id}`),
  platformScopes: () => request<ScopeInfo[]>('/api/resources/platform-scopes'),
  allScopes: () => request<ScopeInfo[]>('/api/scopes'),
  scopes: (resourceId: string) => request<ScopeInfo[]>(`/api/resources/${resourceId}/scopes`),

  create: (payload: CreateResourceRequest) =>
    request<ResourceDetail>('/api/resources', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),

  update: (id: string, payload: UpdateResourceRequest) =>
    request<ResourceDetail>(`/api/resources/${id}`, {
      method: 'PUT',
      body: JSON.stringify(payload),
    }),

  remove: (id: string) => request<void>(`/api/resources/${id}`, { method: 'DELETE' }),

  createScope: (resourceId: string, payload: CreateScopeRequest) =>
    request<ScopeInfo>(`/api/resources/${resourceId}/scopes`, {
      method: 'POST',
      body: JSON.stringify(payload),
    }),

  updateScope: (id: string, payload: UpdateScopeRequest) =>
    request<ScopeInfo>(`/api/scopes/${id}`, {
      method: 'PUT',
      body: JSON.stringify(payload),
    }),

  removeScope: (id: string) => request<void>(`/api/scopes/${id}`, { method: 'DELETE' }),
};
