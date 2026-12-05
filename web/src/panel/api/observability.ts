import { queryString, request } from "@/shared/api/http";
import type {
  GatewaySeriesResponse,
  ObservabilityOverview,
  PlatformAlertPage,
  SecurityAuditPage,
  SecurityAuditSource,
  SecurityAuditSourcesResponse,
} from "@/shared/api/types";

export type SecurityAuditQueryParams = {
  from?: string;
  to?: string;
  cursor?: string;
  limit?: number;
  action?: string;
  actor_id?: string;
  result?: string;
  category?: string;
  gateway_id?: string;
  route_id?: string;
  request_id?: string;
  status?: number;
  reason?: string;
};

/** 安全审计中心：三源独立分页；导出走 GET 下载，复用浏览器 Cookie。 */
export const securityAuditApi = {
  sources: () => request<SecurityAuditSourcesResponse>("/api/security-audit/sources"),
  query: (source: SecurityAuditSource, params: SecurityAuditQueryParams) =>
    request<SecurityAuditPage>(`/api/security-audit/${source}${queryString(params)}`),
  exportPath: (source: SecurityAuditSource, params: SecurityAuditQueryParams) =>
    `/api/security-audit/${source}/export${queryString(params)}`,
};

export type AlertQueryParams = {
  state?: string;
  kind?: string;
  severity?: string;
  page?: number;
  pageSize?: number;
};

/** 网关观测：概览、趋势、告警与手动触发采集/评估。 */
export const observabilityApi = {
  overview: () => request<ObservabilityOverview>("/api/observability/overview"),
  series: (deploymentId: string, hours = 24) =>
    request<GatewaySeriesResponse>(`/api/observability/gateways/${deploymentId}/series?hours=${hours}`),
  alerts: (params: AlertQueryParams) =>
    request<PlatformAlertPage>(`/api/observability/alerts${queryString(params)}`),
  collect: () => request<{ collected: boolean }>("/api/observability/gateways/collect", { method: "POST" }),
  evaluate: () => request<{ evaluated: boolean }>("/api/observability/alerts/evaluate", { method: "POST" }),
};
