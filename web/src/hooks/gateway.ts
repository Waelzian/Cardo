import { useQuery } from '@tanstack/react-query';
import { api } from '../api';

export function useGatewayApplications() {
  return useQuery({
    queryKey: ['gateway-applications'],
    queryFn: api.gateway.applications.list,
  });
}

export function useGatewayApplication(id: string | undefined) {
  return useQuery({
    queryKey: ['gateway-application', id],
    queryFn: () => api.gateway.applications.get(id!),
    enabled: Boolean(id),
  });
}

export function useGatewayClusters() {
  return useQuery({
    queryKey: ['gateway-clusters'],
    queryFn: api.gateway.clusters.list,
  });
}

export function useGatewayCluster(id: string | undefined) {
  return useQuery({
    queryKey: ['gateway-cluster', id],
    queryFn: () => api.gateway.clusters.get(id!),
    enabled: Boolean(id),
  });
}

/** 应用状态是实例本地运行时状态；等待生效时靠轮询收敛。 */
export function useGatewayConfigStatus() {
  return useQuery({
    queryKey: ['gateway-config-status'],
    queryFn: api.gateway.config.status,
    refetchInterval: (query) =>
      query.state.data?.status === 'pending' ? 3000 : false,
  });
}
