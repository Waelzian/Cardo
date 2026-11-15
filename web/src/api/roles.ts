import { request } from './http';
import type { CreateRoleRequest, PermissionInfo, RoleInfo, UpdateRoleRequest } from './types';

export const rolesApi = {
  list: () => request<RoleInfo[]>('/api/roles'),
  permissions: () => request<PermissionInfo[]>('/api/roles/permissions'),
  get: (id: string) => request<RoleInfo>(`/api/roles/${id}`),

  create: (payload: CreateRoleRequest) =>
    request<RoleInfo>('/api/roles', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),

  update: (id: string, payload: UpdateRoleRequest) =>
    request<RoleInfo>(`/api/roles/${id}`, {
      method: 'PUT',
      body: JSON.stringify(payload),
    }),

  remove: (id: string) => request<void>(`/api/roles/${id}`, { method: 'DELETE' }),
};
