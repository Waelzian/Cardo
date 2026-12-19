import { queryString, request } from "@/shared/api/http";
import type {
  NetworkTrafficFlowsResponse,
  NetworkTrafficOverview,
  NetworkTrafficScopesResponse,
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
  serverId?: string;
  iface?: string;
  source?: "auto" | "ebpf" | "agent";
};

export type NetworkTrafficFlowsParams = NetworkTrafficQueryParams & {
  groupBy?: TrafficGroupBy;
  limit?: number;
};

/** 网络流量查询（eBPF 细粒度流 + 节点网卡回退）与范围枚举接口。 */
export const networkTrafficApi = {
  status: () => request<NetworkTrafficStatus>("/api/observability/traffic/status"),
  scopes: () => request<NetworkTrafficScopesResponse>("/api/observability/traffic/scopes"),
  overview: (params: NetworkTrafficQueryParams) =>
    request<NetworkTrafficOverview>(`/api/observability/traffic/overview${queryString(params)}`),
  series: (params: NetworkTrafficQueryParams) =>
    request<NetworkTrafficSeriesResponse>(`/api/observability/traffic/series${queryString(params)}`),
  flows: (params: NetworkTrafficFlowsParams) =>
    request<NetworkTrafficFlowsResponse>(`/api/observability/traffic/flows${queryString(params)}`),
};
