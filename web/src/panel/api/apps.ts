import { queryString, request } from "@/shared/api/http";
import type {
  AppArtifactResponse,
  AppCheckResponse,
  AppDeploymentDetail,
  AppDeploymentListResponse,
  AppDeploymentOperationSummary,
  AppPackageDetail,
  AppPackageListResponse,
  AppPackageSummary,
  AppPackageVersionDetail,
  AppPlacementResponse,
  AppSigningKeyResponse,
  AppStoreSummary,
  ComposeImportResult,
  CreateAppDeploymentPayload,
  AppOperationPayload,
  FreeformDeploymentPayload,
  FreeformDeploymentResult,
  GatewayExposureList,
  ExposeToGatewayPayload,
  GatewayExposureResult,
} from "@/shared/api/types";

const base = "/api/apps";

export const appsApi = {
  packages: {
    list: (query: { search?: string; system?: boolean; page?: number; pageSize?: number } = {}) =>
      request<AppPackageListResponse>(`${base}/packages${queryString(query)}`),
    summary: () => request<AppStoreSummary>(`${base}/packages/summary`),
    get: (id: string) => request<AppPackageDetail>(`${base}/packages/${id}`),
    getVersion: (id: string, versionId: string) =>
      request<AppPackageVersionDetail>(`${base}/packages/${id}/versions/${versionId}`),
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

  placement: (query: { tags?: string; arch?: string; runtime?: "container" | "process" } = {}) =>
    request<AppPlacementResponse>(`${base}/placement-nodes${queryString(query)}`),

  artifacts: {
    upload: (file: File) => {
      const body = new FormData();
      body.append("file", file, file.name);
      return request<AppArtifactResponse>(`${base}/artifacts`, {
        method: "POST",
        body,
      }, { timeoutMs: 10 * 60 * 1000 });
    },
  },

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
    createFreeform: (payload: FreeformDeploymentPayload) =>
      request<FreeformDeploymentResult>(`${base}/deployments/freeform`, {
        method: "POST",
        body: JSON.stringify(payload),
      }),
    saveAsPackage: (
      id: string,
      payload: { slug?: string | null; name?: string | null; version?: string | null; description?: string | null; releaseNotes?: string | null },
    ) =>
      request<AppPackageDetail>(`${base}/deployments/${id}/save-as-package`, {
        method: "POST",
        body: JSON.stringify(payload),
      }),
  },

  exposures: {
    list: (sourceType: string, sourceId: string) =>
      request<GatewayExposureList>(`/api/gateway/exposures${queryString({ sourceType, sourceId })}`),
    create: (payload: ExposeToGatewayPayload) =>
      request<GatewayExposureResult>("/api/gateway/exposures", {
        method: "POST",
        body: JSON.stringify(payload),
      }),
    remove: (routeId: string) =>
      request<void>(`/api/gateway/exposures/${routeId}`, { method: "DELETE" }),
  },

  operations: {
    approve: (id: string) =>
      request<AppDeploymentOperationSummary>(`${base}/operations/${id}/approve`, { method: "POST" }),
    reject: (id: string) =>
      request<AppDeploymentOperationSummary>(`${base}/operations/${id}/reject`, { method: "POST" }),
    cancel: (id: string) =>
      request<AppDeploymentOperationSummary>(`${base}/operations/${id}/cancel`, { method: "POST" }),
  },
};

export type { AppPackageSummary };
