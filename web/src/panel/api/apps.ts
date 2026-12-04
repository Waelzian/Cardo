import { queryString, request } from "@/shared/api/http";
import type {
  AppCheckResponse,
  AppDeploymentDetail,
  AppDeploymentListResponse,
  AppDeploymentOperationSummary,
  AppPackageDetail,
  AppPackageListResponse,
  AppPackageSummary,
  AppPlacementResponse,
  AppSigningKeyResponse,
  AppStoreSummary,
  ComposeImportResult,
  CreateAppDeploymentPayload,
  AppOperationPayload,
} from "@/shared/api/types";

const base = "/api/apps";

export const appsApi = {
  packages: {
    list: (query: { search?: string; system?: boolean; page?: number; pageSize?: number } = {}) =>
      request<AppPackageListResponse>(`${base}/packages${queryString(query)}`),
    summary: () => request<AppStoreSummary>(`${base}/packages/summary`),
    get: (id: string) => request<AppPackageDetail>(`${base}/packages/${id}`),
    publish: (manifest: string, releaseNotes?: string | null) =>
      request<AppPackageDetail>(`${base}/packages`, {
        method: "POST",
        body: JSON.stringify({ manifest, releaseNotes: releaseNotes ?? null }),
      }),
    update: (id: string, payload: { name: string; description?: string | null; iconUrl?: string | null }) =>
      request<AppPackageDetail>(`${base}/packages/${id}`, {
        method: "PUT",
        body: JSON.stringify(payload),
      }),
    remove: (id: string) =>
      request<void>(`${base}/packages/${id}`, { method: "DELETE" }),
    importCompose: (content: string, extra: { slug?: string; name?: string; version?: string; system?: boolean } = {}) =>
      request<ComposeImportResult>(`${base}/packages/import/compose`, {
        method: "POST",
        body: JSON.stringify({ content, ...extra }),
      }),
    signingKey: () => request<AppSigningKeyResponse>(`${base}/packages/signing-key`),
  },

  placement: (query: { tags?: string; environmentId?: string } = {}) =>
    request<AppPlacementResponse>(`${base}/placement-nodes${queryString(query)}`),

  deployments: {
    list: (query: { nodeId?: string; status?: string; search?: string; page?: number; pageSize?: number } = {}) =>
      request<AppDeploymentListResponse>(`${base}/deployments${queryString(query)}`),
    get: (id: string) => request<AppDeploymentDetail>(`${base}/deployments/${id}`),
    operations: (id: string) =>
      request<AppDeploymentOperationSummary[]>(`${base}/deployments/${id}/operations`),
    create: (payload: CreateAppDeploymentPayload) =>
      request<AppDeploymentDetail>(`${base}/deployments`, {
        method: "POST",
        body: JSON.stringify(payload),
      }),
    requestOperation: (id: string, payload: AppOperationPayload) =>
      request<AppDeploymentOperationSummary>(`${base}/deployments/${id}/operations`, {
        method: "POST",
        body: JSON.stringify(payload),
      }),
    check: (id: string) =>
      request<AppCheckResponse>(`${base}/deployments/${id}/check`, { method: "POST" }),
  },

  operations: {
    approve: (id: string) =>
      request<AppDeploymentOperationSummary>(`${base}/operations/${id}/approve`, { method: "POST" }),
    reject: (id: string) =>
      request<AppDeploymentOperationSummary>(`${base}/operations/${id}/reject`, { method: "POST" }),
  },
};

export type { AppPackageSummary };
