import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { errorMessage, consumerGroupsApi, consumersApi } from "@/panel/api";
import type { GatewayConsumer, GatewayConsumerGroup } from "@/shared/api/types";

export type ConsumersTab = "consumers" | "groups";

export type ConsumerDeleteKind = "consumer" | "group";

export type ConsumerDeleteTarget =
  | { kind: "consumer"; consumer: GatewayConsumer }
  | { kind: "group"; group: GatewayConsumerGroup };

const PAGE_SIZE = 25;

/**
 * Consumer and consumer-group data for the consumers surface: deployment-scoped
 * lists, option lists, selections, detail queries, and the delete mutation.
 */
export function useConsumersData({
  deploymentId,
  tab,
  search,
  page,
  onRemoved,
  onError,
}: {
  deploymentId: string | null;
  tab: ConsumersTab;
  search: string;
  page: number;
  onRemoved: (kind: ConsumerDeleteKind) => void;
  onError: (message: string) => void;
}) {
  const queryClient = useQueryClient();
  const [consumerId, setConsumerId] = useState<string | null>(null);
  const [groupId, setGroupId] = useState<string | null>(null);

  useEffect(() => {
    setConsumerId(null);
    setGroupId(null);
  }, [deploymentId]);

  const consumerCount = useQuery({
    queryKey: ["gateway-consumers", "count", deploymentId],
    queryFn: () => consumersApi.list(deploymentId!, { pageSize: 1 }),
    enabled: Boolean(deploymentId),
    staleTime: 15_000,
  });
  const groupOptions = useQuery({
    queryKey: ["gateway-consumer-groups", "options", deploymentId],
    queryFn: () => consumerGroupsApi.list(deploymentId!, { pageSize: 100 }),
    enabled: Boolean(deploymentId),
    staleTime: 15_000,
  });
  const consumers = useQuery({
    queryKey: ["gateway-consumers", "list", deploymentId, search, page],
    queryFn: () =>
      consumersApi.list(deploymentId!, {
        search: search || undefined,
        page,
        pageSize: PAGE_SIZE,
      }),
    enabled: Boolean(deploymentId) && tab === "consumers",
    placeholderData: keepPreviousData,
  });
  const groups = useQuery({
    queryKey: ["gateway-consumer-groups", "list", deploymentId, search, page],
    queryFn: () =>
      consumerGroupsApi.list(deploymentId!, {
        search: search || undefined,
        page,
        pageSize: PAGE_SIZE,
      }),
    enabled: Boolean(deploymentId) && tab === "groups",
    placeholderData: keepPreviousData,
  });

  const consumerRows = consumers.data?.items ?? [];
  const groupRows = groups.data?.items ?? [];

  useEffect(() => {
    if (tab !== "consumers") {
      return;
    }

    if (consumerRows.length === 0) {
      setConsumerId(null);
    } else if (!consumerId || !consumerRows.some((row) => row.id === consumerId)) {
      setConsumerId(consumerRows[0].id);
    }
  }, [consumerRows, consumerId, tab]);

  useEffect(() => {
    if (tab !== "groups") {
      return;
    }

    if (groupRows.length === 0) {
      setGroupId(null);
    } else if (!groupId || !groupRows.some((row) => row.id === groupId)) {
      setGroupId(groupRows[0].id);
    }
  }, [groupRows, groupId, tab]);

  const consumerDetail = useQuery({
    queryKey: ["gateway-consumer", consumerId],
    queryFn: () => consumersApi.get(consumerId!),
    enabled: Boolean(consumerId) && tab === "consumers",
  });
  const groupDetail = useQuery({
    queryKey: ["gateway-consumer-group", groupId],
    queryFn: () => consumerGroupsApi.get(groupId!),
    enabled: Boolean(groupId) && tab === "groups",
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-consumers"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-consumer"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-consumer-groups"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-consumer-group"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
  };

  const remove = useMutation({
    mutationFn: (target: ConsumerDeleteTarget) =>
      target.kind === "consumer"
        ? consumersApi.remove(target.consumer.id)
        : consumerGroupsApi.remove(target.group.id),
    onSuccess: (_data, target) => {
      onRemoved(target.kind);
      invalidate();
    },
    onError: (error) => onError(errorMessage(error)),
  });

  const activeList = tab === "consumers" ? consumers : groups;

  return {
    listLoading: activeList.isLoading,
    listError: activeList.isError,
    refetchList: () => { void activeList.refetch(); },
    consumerCount: consumerCount.data?.total ?? 0,
    groupCount: groupOptions.data?.total ?? 0,
    groupOptions: groupOptions.data?.items ?? [],
    consumerRows,
    groupRows,
    consumerTotal: consumers.data?.total ?? 0,
    groupTotal: groups.data?.total ?? 0,
    consumerId,
    setConsumerId,
    groupId,
    setGroupId,
    consumerDetail,
    groupDetail,
    remove,
    invalidate,
  };
}
