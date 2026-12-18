import { queryString, request } from "@/shared/api/http";
import { deploymentsApi } from "@/panel/api/gateway/deployments";
import type { DeploymentSummary } from "@/shared/api/types";
import type {
  Certificate,
  CertificateBindingSummaryResponse,
  CertificateBindingUsage,
  CertificateIssuer,
  CertificateIssuerPayload,
  CertificateIssuerTestResult,
  CertificatePayload,
  CertificateSummary,
  GatewayCertificateBinding,
  GatewayCertificateBindingPayload,
  UpdateCertificatePayload,
  UpdateGatewayCertificateBindingPayload,
} from "@/shared/api/types/certificates";
import type { PagedResponse } from "@/shared/api/types/gateway";

export interface CertificateQuery {
  page?: number;
  pageSize?: number;
  search?: string;
  source?: string;
  status?: string;
}

export const certificatesApi = {
  list: (query: CertificateQuery = {}) =>
    request<PagedResponse<Certificate>>(`/api/certificates${queryString({ ...query })}`),
  summary: () => request<CertificateSummary>("/api/certificates/summary"),
  get: (id: string) => request<Certificate>(`/api/certificates/${id}`),
  bindings: (id: string) =>
    request<Certificate["bindings"]>(`/api/certificates/${id}/bindings`),
  create: (payload: CertificatePayload) =>
    request<Certificate>("/api/certificates", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: UpdateCertificatePayload) =>
    request<Certificate>(`/api/certificates/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  remove: (id: string) =>
    request<void>(`/api/certificates/${id}`, { method: "DELETE" }),
  renew: (id: string) =>
    request<Certificate>(`/api/certificates/${id}/renew`, { method: "POST" }),
};

export const certificateIssuersApi = {
  list: () => request<CertificateIssuer[]>("/api/control/certificate-issuers"),
  get: (id: string) =>
    request<CertificateIssuer>(`/api/control/certificate-issuers/${id}`),
  create: (payload: CertificateIssuerPayload) =>
    request<CertificateIssuer>("/api/control/certificate-issuers", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: CertificateIssuerPayload & { version: string }) => {
    const { version, ...issuer } = payload;
    return request<CertificateIssuer>(`/api/control/certificate-issuers/${id}`, {
      method: "PUT",
      body: JSON.stringify({ issuer, version }),
    });
  },
  remove: (id: string) =>
    request<void>(`/api/control/certificate-issuers/${id}`, { method: "DELETE" }),
  test: (id: string) =>
    request<CertificateIssuerTestResult>(`/api/control/certificate-issuers/${id}/test`, {
      method: "POST",
    }),
};

export interface CertificateBindingQuery {
  page?: number;
  pageSize?: number;
  search?: string;
  usage?: string;
  status?: string;
  source?: string;
}

export const certificateBindingsApi = {
  list: (deploymentId: string, query: CertificateBindingQuery = {}) =>
    request<PagedResponse<GatewayCertificateBinding>>(
      `/api/gateway/deployments/${deploymentId}/certificate-bindings${queryString({ ...query })}`,
    ),
  summary: (deploymentId: string) =>
    request<CertificateBindingSummaryResponse>(
      `/api/gateway/deployments/${deploymentId}/certificate-bindings/summary`,
    ),
  get: (id: string) =>
    request<GatewayCertificateBinding>(`/api/gateway/certificate-bindings/${id}`),
  usage: (id: string) =>
    request<CertificateBindingUsage>(`/api/gateway/certificate-bindings/${id}/usage`),
  create: (deploymentId: string, payload: GatewayCertificateBindingPayload) =>
    request<GatewayCertificateBinding>(
      `/api/gateway/deployments/${deploymentId}/certificate-bindings`,
      {
        method: "POST",
        body: JSON.stringify(payload),
      },
    ),
  update: (id: string, payload: UpdateGatewayCertificateBindingPayload) =>
    request<GatewayCertificateBinding>(`/api/gateway/certificate-bindings/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  remove: (id: string) =>
    request<void>(`/api/gateway/certificate-bindings/${id}`, { method: "DELETE" }),
};

async function listAllPages<T>(
  load: (page: number, pageSize: number) => Promise<PagedResponse<T>>,
): Promise<T[]> {
  const pageSize = 100;
  const items: T[] = [];
  let page = 1;
  let total = Number.POSITIVE_INFINITY;

  while (items.length < total) {
    const result = await load(page, pageSize);
    items.push(...result.items);
    total = result.total;
    if (result.items.length < pageSize) {
      break;
    }
    page += 1;
  }

  return items;
}

export async function listAllCertificates(
  query: Omit<CertificateQuery, "page" | "pageSize"> = {},
): Promise<Certificate[]> {
  return listAllPages((page, pageSize) => certificatesApi.list({ ...query, page, pageSize }));
}

export async function listAllDeployments(): Promise<DeploymentSummary[]> {
  return listAllPages((page, pageSize) => deploymentsApi.list({ page, pageSize }));
}
