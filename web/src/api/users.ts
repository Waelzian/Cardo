import { request } from './http';
import type {
  CreateUserRequest,
  CreateUserResponse,
  Group,
  InvitationInfo,
  RoleRef,
  SessionInfo,
  UpdateUserRequest,
  UserDetail,
  UserListResponse,
} from './types';

export interface UserListQuery {
  search?: string;
  status?: string;
  groupId?: string;
  page?: number;
  pageSize?: number;
}

export const usersApi = {
  list: (query: UserListQuery = {}) => {
    const params = new URLSearchParams();
    if (query.search) params.set('search', query.search);
    if (query.status) params.set('status', query.status);
    if (query.groupId) params.set('groupId', query.groupId);
    params.set('page', String(query.page ?? 1));
    params.set('pageSize', String(query.pageSize ?? 20));

    return request<UserListResponse>(`/api/users?${params.toString()}`);
  },

  get: (id: string) => request<UserDetail>(`/api/users/${id}`),
  create: (payload: CreateUserRequest) =>
    request<CreateUserResponse>('/api/users', { method: 'POST', body: JSON.stringify(payload) }),
  update: (id: string, payload: UpdateUserRequest) =>
    request<UserDetail>(`/api/users/${id}`, { method: 'PUT', body: JSON.stringify(payload) }),
  setStatus: (id: string, status: 'active' | 'disabled') =>
    request<UserDetail>(`/api/users/${id}/status`, {
      method: 'POST',
      body: JSON.stringify({ status }),
    }),
  remove: (id: string) => request<void>(`/api/users/${id}`, { method: 'DELETE' }),
  setGroups: (id: string, groupIds: string[]) =>
    request<UserDetail>(`/api/users/${id}/groups`, {
      method: 'PUT',
      body: JSON.stringify({ groupIds }),
    }),
  setRoles: (id: string, roleIds: string[]) =>
    request<UserDetail>(`/api/users/${id}/roles`, {
      method: 'PUT',
      body: JSON.stringify({ roleIds }),
    }),
  resendInvitation: (id: string) =>
    request<InvitationInfo>(`/api/users/${id}/invitation`, { method: 'POST' }),
  resetMfa: (id: string) => request<UserDetail>(`/api/users/${id}/mfa/reset`, { method: 'POST' }),
  sessions: (id: string) => request<SessionInfo[]>(`/api/users/${id}/sessions`),
  revokeSession: (id: string, sid: string) =>
    request<void>(`/api/users/${id}/sessions/${sid}`, { method: 'DELETE' }),
};

export const groupsApi = {
  list: () => request<Group[]>('/api/groups'),
  create: (name: string, description: string | null) =>
    request<Group>('/api/groups', {
      method: 'POST',
      body: JSON.stringify({ name, description }),
    }),
  update: (id: string, name: string, description: string | null) =>
    request<Group>(`/api/groups/${id}`, {
      method: 'PUT',
      body: JSON.stringify({ name, description }),
    }),
  remove: (id: string) => request<void>(`/api/groups/${id}`, { method: 'DELETE' }),
  roles: (id: string) => request<RoleRef[]>(`/api/groups/${id}/roles`),
  setRoles: (id: string, roleIds: string[]) =>
    request<RoleRef[]>(`/api/groups/${id}/roles`, {
      method: 'PUT',
      body: JSON.stringify({ roleIds }),
    }),
};
