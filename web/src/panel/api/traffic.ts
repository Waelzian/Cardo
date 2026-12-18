import { queryString, request } from "@/shared/api/http";
import type {
  NetworkTrafficFlowsResponse,
  NetworkTrafficOverview,
  NetworkTrafficSeriesResponse,
  NetworkTrafficStatus,
  TrafficGroupBy,
  TrafficWindow,
} from "@/shared/api/types";

export type NetworkTrafficQueryParams = {
  window?: TrafficWindow;
  protocol?: string;
  port?: string;
  direction?: string;
  serviceName?: string;
};

export type NetworkTrafficFlowsParams = NetworkTrafficQueryParams & {
  groupBy?: TrafficGroupBy;
  limit?: number;
};

/** 基于 eBPF + VictoriaMetrics 的全量网络流量（L4/L7/长连接）查询与分类聚合接口。 */
export const networkTrafficApi = {
  status: () => request<NetworkTrafficStatus>("/api/observability/traffic/status"),
  overview: (params: NetworkTrafficQueryParams) =>
    request<NetworkTrafficOverview>(`/api/observability/traffic/overview${queryString(params)}`),
  series: (params: NetworkTrafficQueryParams) =>
    request<NetworkTrafficSeriesResponse>(`/api/observability/traffic/series${queryString(params)}`),
  flows: (params: NetworkTrafficFlowsParams) =>
    request<NetworkTrafficFlowsResponse>(`/api/observability/traffic/flows${queryString(params)}`),
};
