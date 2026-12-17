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

export type LiveLogSource = "all" | "gateway_log" | "gateway_stream" | "container";

export type LiveLogEntry = Record<string, unknown> & {
  _time?: string;
  _msg?: string;
  source?: string;
  level?: string;
  status?: number | string;
  gateway_id?: string;
  container_name?: string;
  server_id?: string;
  path?: string;
  request_path?: string;
  message?: string;
};

export type JaegerSpan = {
  traceID: string;
  spanID: string;
  operationName: string;
  startTime: number;
  duration: number;
  processID?: string;
  references?: Array<{ refType: string; traceID: string; spanID: string }>;
  tags?: Array<{ key: string; type?: string; value: unknown }>;
};

export type JaegerTrace = {
  traceID: string;
  spans: JaegerSpan[];
  processes?: Record<string, { serviceName: string }>;
};

/** 实时日志流 (SSE) 与链路追踪查询。 */
export const observerLiveApi = {
  queryLogs: (params: { source: LiveLogSource; q?: string; minutes?: number; limit?: number }) =>
    request<{ items: LiveLogEntry[]; error?: string }>(`/api/observability/logs/query${queryString(params)}`),
  tailLogsUrl: (params: { source: LiveLogSource; q?: string }) =>
    `/api/observability/logs/tail${queryString(params)}`,
  traceServices: () => request<{ data: string[]; error?: string }>("/api/observability/traces/services"),
  listTraces: (params: { service?: string; limit?: number; lookback?: string }) =>
    request<{ data: JaegerTrace[]; error?: string }>(`/api/observability/traces${queryString(params)}`),
};
