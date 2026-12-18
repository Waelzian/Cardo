import { request } from "@/shared/api/http";

export type EnvironmentTier = "development" | "staging" | "production";
export type EnvironmentRole = "admin" | "operator" | "viewer";

export interface ProjectSummary {
  id: string;
  slug: string;
  name: string;
  description: string | null;
  isDefault: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
  environmentCount: number;
}

export interface EnvironmentSummary {
  id: string;
  projectId: string;
  projectSlug: string;
  projectName: string;
  slug: string;
  name: string;
  tier: EnvironmentTier;
  description: string | null;
  isDefault: boolean;
  effectiveRole: EnvironmentRole;
  requireApprovalForDeploy: boolean;
  requireMfaForRelease: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface AccessibleEnvironmentsResponse {
  isPlatformAdmin: boolean;
  environments: EnvironmentSummary[];
}

export interface CreateProjectPayload {
  slug: string;
  name: string;
  description: string | null;
}

export interface UpdateProjectPayload {
  name: string;
  description: string | null;
}

export interface CreateEnvironmentPayload {
  slug: string;
  name: string;
  tier: EnvironmentTier;
  description: string | null;
  requireApprovalForDeploy?: boolean;
  requireMfaForRelease?: boolean;
}

export interface UpdateEnvironmentPayload {
  name: string;
  tier: EnvironmentTier;
  description: string | null;
  requireApprovalForDeploy?: boolean;
  requireMfaForRelease?: boolean;
}

export interface EnvironmentMemberSummary {
  id: string;
  environmentId: string;
  userId: string;
  role: EnvironmentRole;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface UpsertEnvironmentMemberPayload {
  userId: string;
  role: EnvironmentRole;
}

export const workspacesApi = {
  accessible: () => request<AccessibleEnvironmentsResponse>("/api/environments/accessible"),

  listProjects: () => request<ProjectSummary[]>("/api/projects"),

  createProject: (payload: CreateProjectPayload) =>
    request<ProjectSummary>("/api/projects", {
      method: "POST",
      body: JSON.stringify(payload),
    }),

  updateProject: (id: string, payload: UpdateProjectPayload) =>
    request<ProjectSummary>(`/api/projects/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  deleteProject: (id: string) =>
    request<void>(`/api/projects/${id}`, { method: "DELETE" }),

  listEnvironments: (projectId: string) =>
    request<EnvironmentSummary[]>(`/api/projects/${projectId}/environments`),

  createEnvironment: (projectId: string, payload: CreateEnvironmentPayload) =>
    request<EnvironmentSummary>(`/api/projects/${projectId}/environments`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),

  updateEnvironment: (id: string, payload: UpdateEnvironmentPayload) =>
    request<EnvironmentSummary>(`/api/environments/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  deleteEnvironment: (id: string) =>
    request<void>(`/api/environments/${id}`, { method: "DELETE" }),

  listMembers: (environmentId: string) =>
    request<EnvironmentMemberSummary[]>(`/api/environments/${environmentId}/members`),

  upsertMember: (environmentId: string, payload: UpsertEnvironmentMemberPayload) =>
    request<EnvironmentMemberSummary>(`/api/environments/${environmentId}/members`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),

  removeMember: (environmentId: string, userId: string) =>
    request<void>(`/api/environments/${environmentId}/members/${userId}`, {
      method: "DELETE",
    }),
};
