import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { changesetsApi, errorMessage, releasesApi } from "@/panel/api";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export type ReleasesTab = "changes" | "history";

export const RELEASES_PAGE_SIZE = 25;

const isActive = (status: string | undefined) => status === "queued" || status === "applying";

/** 发布页的数据与动作：列表/详情轮询、变更集，以及发布、回退、重试、取消、收尾。 */
export function useReleases(
  depId: string | null,
  tab: ReleasesTab,
  page: number,
  selectedId: string | null,
) {
  const queryClient = useQueryClient();
  const { t } = useI18n();
  const { notify } = useToast();

  const invalidate = () => {
    void queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
    void queryClient.invalidateQueries({ queryKey: ["gateway-releases"] });
    void queryClient.invalidateQueries({ queryKey: ["gateway-release"] });
    void queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
  };

  const changeset = useQuery({
    queryKey: ["gateway-changeset", depId],
    queryFn: () => changesetsApi.get(depId!),
    enabled: Boolean(depId),
    staleTime: 5_000,
  });

  const history = useQuery({
    queryKey: ["gateway-releases", depId, page],
    queryFn: () => releasesApi.list(depId!, { page, pageSize: RELEASES_PAGE_SIZE }),
    enabled: Boolean(depId) && tab === "history",
    refetchInterval: (query) =>
      (query.state.data?.items.some((item) => isActive(item.status)) ? 3_000 : false),
  });

  const detail = useQuery({
    queryKey: ["gateway-release", depId, selectedId],
    queryFn: () => releasesApi.get(depId!, selectedId!),
    enabled: Boolean(depId && selectedId),
    refetchInterval: (query) => (isActive(query.state.data?.summary.status) ? 3_000 : false),
  });

  const publish = useMutation({
    mutationFn: (note: string | null) => releasesApi.create(depId!, note),
    onSuccess: () => {
      notify("success", t("gateway.releases.requested"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const rollback = useMutation({
    mutationFn: ({ releaseId, note }: { releaseId: string; note: string | null }) =>
      releasesApi.rollback(depId!, releaseId, note),
    onSuccess: () => {
      notify("success", t("gateway.releases.rollbackRequested"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const retry = useMutation({
    mutationFn: ({ releaseId, note }: { releaseId: string; note: string | null }) =>
      releasesApi.retry(depId!, releaseId, note),
    onSuccess: () => {
      notify("success", t("gateway.releases.actionDone"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const cancel = useMutation({
    mutationFn: (releaseId: string) => releasesApi.cancel(depId!, releaseId),
    onSuccess: () => {
      notify("success", t("gateway.releases.actionDone"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const finalize = useMutation({
    mutationFn: (releaseId: string) => releasesApi.finalize(depId!, releaseId),
    onSuccess: () => {
      notify("success", t("gateway.releases.actionDone"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  return { changeset, history, detail, publish, rollback, retry, cancel, finalize };
}
