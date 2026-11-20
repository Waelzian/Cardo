import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../api';

/** 变更集是派生视图；发布/回滚成功后要连草稿相关缓存一起失效。 */
export function useGatewayChangeset() {
  return useQuery({
    queryKey: ['gateway-changeset'],
    queryFn: api.gatewayPublish.changeset,
  });
}

export function useGatewayPublishes() {
  return useQuery({
    queryKey: ['gateway-publishes'],
    queryFn: api.gatewayPublish.list,
  });
}

export function useGatewayPublishDetail(id: string | undefined) {
  return useQuery({
    queryKey: ['gateway-publish-detail', id],
    queryFn: () => api.gatewayPublish.get(id!),
    enabled: Boolean(id),
  });
}

export function useGatewayPublish() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (note: string | null) => api.gatewayPublish.publish({ note }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['gateway-changeset'] });
      void queryClient.invalidateQueries({ queryKey: ['gateway-publishes'] });
      void queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
    },
  });
}

export function useGatewayRollback() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, note }: { id: string; note: string | null }) =>
      api.gatewayPublish.rollback(id, { note }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['gateway-changeset'] });
      void queryClient.invalidateQueries({ queryKey: ['gateway-publishes'] });
      void queryClient.invalidateQueries({ queryKey: ['gateway-config-status'] });
    },
  });
}
