import { queryString, request } from "@/shared/api/http";
import type {
  Changeset,
  DriftReport,
  PagedResponse,
  PrecheckResult,
  ReconcileRun,
  ReleaseDetail,
  ReleaseSummary,
  DriftDisposition,
  DriftDispositionPayload,
  DriftFixResult,
  DriftCheck,
} from "@/shared/api/types";
import type { PagedQuery } from "./registry";

export const changesetsApi = {
  get: (deploymentId: string) =>
    request<Changeset>(`/api/gateway/deployments/${deploymentId}/changeset`),
};

export const releasesApi = {
  list: (deploymentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<ReleaseSummary>>(
      `/api/gateway/deployments/${deploymentId}/releases${queryString({ ...query })}`,
    ),
  get: (deploymentId: string, releaseId: string) =>
    request<ReleaseDetail>(`/api/gateway/deployments/${deploymentId}/releases/${releaseId}`),
  precheck: (deploymentId: string) =>
    request<PrecheckResult>(`/api/gateway/deployments/${deploymentId}/releases/precheck`, {
      method: "POST",
    }),
  create: (deploymentId: string, note: string | null) =>
    request<ReleaseSummary>(`/api/gateway/deployments/${deploymentId}/releases`, {
      method: "POST",
      body: JSON.stringify({ note }),
    }),
  rollback: (deploymentId: string, releaseId: string, note: string | null) =>
    request<ReleaseSummary>(
      `/api/gateway/deployments/${deploymentId}/releases/${releaseId}/rollback`,
      { method: "POST", body: JSON.stringify({ note }) },
    ),
  cancel: (deploymentId: string, releaseId: string) =>
    request<ReleaseSummary>(
      `/api/gateway/deployments/${deploymentId}/releases/${releaseId}/cancel`,
      { method: "POST" },
    ),
  retry: (deploymentId: string, releaseId: string, note: string | null) =>
    request<ReleaseSummary>(
      `/api/gateway/deployments/${deploymentId}/releases/${releaseId}/retry`,
      { method: "POST", body: JSON.stringify({ note }) },
    ),
  finalize: (deploymentId: string, releaseId: string) =>
    request<ReleaseSummary>(
      `/api/gateway/deployments/${deploymentId}/releases/${releaseId}/finalize`,
      { method: "POST" },
    ),
};

export const driftApi = {
  list: (deploymentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<DriftReport>>(
      `/api/gateway/deployments/${deploymentId}/drift${queryString({ ...query })}`,
    ),
  get: (deploymentId: string, reportId: string) =>
    request<DriftReport>(`/api/gateway/deployments/${deploymentId}/drift/${reportId}`),
  check: (deploymentId: string) =>
    request<DriftCheck>(`/api/gateway/deployments/${deploymentId}/drift/check`, {
      method: "POST",
    }),
  reconcile: (deploymentId: string) =>
    request<ReconcileRun>(`/api/gateway/deployments/${deploymentId}/reconcile`, {
      method: "POST",
    }),
  runs: (deploymentId: string, query: PagedQuery = {}) =>
    request<PagedResponse<ReconcileRun>>(
      `/api/gateway/deployments/${deploymentId}/reconcile-runs${queryString({ ...query })}`,
    ),
  dispositions: (deploymentId: string, active?: boolean) =>
    request<DriftDisposition[]>(
      `/api/gateway/deployments/${deploymentId}/drift/dispositions${queryString({ active })}`,
    ),
  createDisposition: (deploymentId: string, payload: DriftDispositionPayload) =>
    request<DriftDisposition>(
      `/api/gateway/deployments/${deploymentId}/drift/dispositions`,
      { method: "POST", body: JSON.stringify(payload) },
    ),
  revokeDisposition: (deploymentId: string, dispositionId: string) =>
    request<DriftDisposition>(
      `/api/gateway/deployments/${deploymentId}/drift/dispositions/${dispositionId}`,
      { method: "DELETE" },
    ),
  fix: (
    deploymentId: string,
    payload: {
      kind: string;
      resourceId: string;
      itemType: string;
      observedHash: string;
      deleteOrphan?: boolean;
    },
  ) =>
    request<DriftFixResult>(`/api/gateway/deployments/${deploymentId}/drift/fix`, {
      method: "POST",
      body: JSON.stringify(payload),
    }),
};
