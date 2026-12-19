import { useQueries, useQuery } from "@tanstack/react-query";
import { useCallback, useMemo } from "react";
import { appsApi, realtimeMapApi, registryApi, serversApi } from "@/panel/api";
import type {
  AppDeploymentSummary,
  GatewayRegistryEntry,
  Server,
  ServerMetricSample,
} from "@/shared/api/types";
import { useRealtimeMapStream, type RealtimeMapState } from "../realtime/useRealtimeMapStream";

const MAX_PAGES = 10;

async function collectGateways(): Promise<GatewayRegistryEntry[]> {
  const items: GatewayRegistryEntry[] = [];
  for (let page = 1; page <= MAX_PAGES; page += 1) {
    const response = await registryApi.list({ page, pageSize: 100 });
    items.push(...response.items);
    if (response.items.length === 0 || items.length >= response.total) {
      break;
    }
  }
  return items;
}

export async function collectDeployments(): Promise<AppDeploymentSummary[]> {
  const items: AppDeploymentSummary[] = [];
  for (let page = 1; page <= MAX_PAGES; page += 1) {
    const response = await appsApi.deployments.list({ page, pageSize: 100 });
    items.push(...response.items);
    if (response.items.length === 0 || items.length >= response.total) {
      break;
    }
  }
  return items;
}

export type TopologySource = {
  gateways: GatewayRegistryEntry[];
  servers: Server[];
  apps: AppDeploymentSummary[];
  realtime: RealtimeMapState;
  loading: boolean;
  error: boolean;
  refetch: () => void;
};

export function useTopologySource(canGateway: boolean, canServers: boolean, canApps: boolean): TopologySource {
  const gatewaysQuery = useQuery({
    queryKey: ["overview-topology", "gateways"],
    queryFn: collectGateways,
    enabled: canGateway,
    staleTime: 30_000,
    refetchOnWindowFocus: false,
  });
  const serversQuery = useQuery({
    queryKey: ["overview-topology", "servers"],
    queryFn: () => serversApi.listAll(),
    enabled: canServers,
    staleTime: 30_000,
    refetchOnWindowFocus: false,
  });
  const appsQuery = useQuery({
    queryKey: ["overview-topology", "deployments"],
    queryFn: collectDeployments,
    enabled: canApps,
    staleTime: 30_000,
    refetchOnWindowFocus: false,
  });

  // 共享实时页的 status 缓存；只有数据面开启时才建立 SSE，避免错误重连循环。
  const statusQuery = useQuery({
    queryKey: ["realtime-map-status"],
    queryFn: realtimeMapApi.status,
    enabled: canGateway,
    staleTime: 60_000,
    refetchOnWindowFocus: false,
  });
  const realtime = useRealtimeMapStream(canGateway && statusQuery.data?.enabled === true);

  const refetch = useCallback(() => {
    void gatewaysQuery.refetch();
    void serversQuery.refetch();
    void appsQuery.refetch();
    void statusQuery.refetch();
  }, [gatewaysQuery, serversQuery, appsQuery, statusQuery]);

  return useMemo(
    () => ({
      gateways: gatewaysQuery.data ?? [],
      servers: serversQuery.data ?? [],
      apps: appsQuery.data ?? [],
      realtime,
      loading: gatewaysQuery.isLoading || serversQuery.isLoading || appsQuery.isLoading,
      error: gatewaysQuery.isError || serversQuery.isError || appsQuery.isError,
      refetch,
    }),
    [
      gatewaysQuery.data,
      gatewaysQuery.isLoading,
      gatewaysQuery.isError,
      serversQuery.data,
      serversQuery.isLoading,
      serversQuery.isError,
      appsQuery.data,
      appsQuery.isLoading,
      appsQuery.isError,
      realtime,
      refetch,
    ],
  );
}

/** 只为当前可见的节点拉取真实遥测；避免对上百个节点同时发请求。 */
export function useServerTelemetry(serverIds: string[]): Map<string, ServerMetricSample | null> {
  const results = useQueries({
    queries: serverIds.map((id) => ({
      queryKey: ["server-telemetry", id, "10m"],
      queryFn: () => serversApi.telemetry(id),
      staleTime: 15_000,
      refetchInterval: 20_000,
    })),
  });

  return useMemo(() => {
    const map = new Map<string, ServerMetricSample | null>();
    serverIds.forEach((id, index) => {
      map.set(id, results[index]?.data?.latest ?? null);
    });
    return map;
  }, [serverIds, results]);
}
