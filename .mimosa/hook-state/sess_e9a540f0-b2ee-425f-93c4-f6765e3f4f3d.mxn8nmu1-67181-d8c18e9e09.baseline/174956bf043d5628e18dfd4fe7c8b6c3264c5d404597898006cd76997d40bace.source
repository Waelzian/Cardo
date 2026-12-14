import { queryString, request } from "@/shared/api/http";
import type {
  CreateUserResponse,
  Group,
  InvitationInfo,
  PermissionInfo,
  Role,
  RoleRef,
  UserDetail,
  UserListResponse,
} from "@/shared/api/types";
import type { AccountSessionInfo } from "@/shared/api/types";

export interface UserListQuery {
  search?: string;
  status?: string;
  groupId?: string;
  page?: number;
  pageSize?: number;
}

export interface CreateUserPayload {
  userName: string;
  email: string | null;
  displayName: string | null;
  roleIds: string[];
  mfaRequired: boolean | null;
  groupIds: string[];
  sendInvitation: boolean;
}

export interface UpdateUserPayload {
  displayName: string;
  email: string | null;
  roleIds: string[];
  mfaRequired: boolean | null;
  groupIds: string[];
}

export const usersApi = {
  list: (query: UserListQuery = {}) =>
    request<UserListResponse>(`/api/identity/users${queryString({ ...query })}`),

  get: (id: string) => request<UserDetail>(`/api/identity/users/${id}`),

  create: (payload: CreateUserPayload) =>
    request<CreateUserResponse>("/api/identity/users", {
      method: "POST",
      body: JSON.stringify(payload),
    }),

  update: (id: string, payload: UpdateUserPayload) =>
    request<UserDetail>(`/api/identity/users/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  setStatus: (id: string, status: "active" | "disabled") =>
    request<UserDetail>(`/api/identity/users/${id}/status`, {
      method: "POST",
      body: JSON.stringify({ status }),
    }),

  remove: (id: string) => request<void>(`/api/identity/users/${id}`, { method: "DELETE" }),

  setGroups: (id: string, groupIds: string[]) =>
    request<UserDetail>(`/api/identity/users/${id}/groups`, {
      method: "PUT",
      body: JSON.stringify({ groupIds }),
    }),

  setRoles: (id: string, roleIds: string[]) =>
    request<UserDetail>(`/api/identity/users/${id}/roles`, {
      method: "PUT",
      body: JSON.stringify({ roleIds }),
    }),

  resendInvitation: (id: string) =>
    request<InvitationInfo>(`/api/identity/users/${id}/invitation`, { method: "POST" }),

  resetMfa: (id: string) =>
    request<UserDetail>(`/api/identity/users/${id}/mfa/reset`, { method: "POST" }),

  sessions: (id: string) =>
    request<AccountSessionInfo[]>(`/api/identity/users/${id}/sessions`),

  revokeSession: (id: string, sid: string) =>
    request<void>(`/api/identity/users/${id}/sessions/${sid}`, { method: "DELETE" }),
};

export const groupsApi = {
  list: () => request<Group[]>("/api/identity/groups"),

  create: (name: string, description: string | null) =>
    request<Group>("/api/identity/groups", {
      method: "POST",
      body: JSON.stringify({ name, description }),
    }),

  update: (id: string, name: string, description: string | null) =>
    request<Group>(`/api/identity/groups/${id}`, {
      method: "PUT",
      body: JSON.stringify({ name, description }),
    }),

  remove: (id: string) => request<void>(`/api/identity/groups/${id}`, { method: "DELETE" }),

  roles: (id: string) => request<RoleRef[]>(`/api/identity/groups/${id}/roles`),

  setRoles: (id: string, roleIds: string[]) =>
    request<RoleRef[]>(`/api/identity/groups/${id}/roles`, {
      method: "PUT",
      body: JSON.stringify({ roleIds }),
    }),
};

export const rolesApi = {
  list: () => request<Role[]>("/api/identity/roles"),

  permissions: () => request<PermissionInfo[]>("/api/identity/roles/permissions"),

  get: (id: string) => request<Role>(`/api/identity/roles/${id}`),

  create: (name: string, description: string | null, permissions: string[]) =>
    request<Role>("/api/identity/roles", {
      method: "POST",
      body: JSON.stringify({ name, description, permissions }),
    }),

  update: (id: string, name: string, description: string | null, permissions: string[]) =>
    request<Role>(`/api/identity/roles/${id}`, {
      method: "PUT",
      body: JSON.stringify({ name, description, permissions }),
    }),

  remove: (id: string) => request<void>(`/api/identity/roles/${id}`, { method: "DELETE" }),
};
