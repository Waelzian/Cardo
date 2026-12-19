import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { driftApi, errorMessage } from "@/panel/api";
import type { DriftItem } from "@/shared/api/types";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function useDriftQueries({
  depId,
  tab,
  onReconcileDone,
  onReconcileError,
  onFixDone,
  onFixError,
}: {
  depId: string | null | undefined;
  tab: "reports" | "runs";
  onReconcileDone: () => void;
  onReconcileError: () => void;
  onFixDone: () => void;
  onFixError: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();

  const reports = useQuery({
    queryKey: ["gateway-drift", depId],
    queryFn: () => driftApi.list(depId!, { pageSize: 100 }),
    enabled: Boolean(depId),
    placeholderData: keepPreviousData,
    refetchInterval: 30_000,
    refetchIntervalInBackground: false,
  });

  const runs = useQuery({
    queryKey: ["gateway-reconcile-runs", depId],
    queryFn: () => driftApi.runs(depId!, { pageSize: 50 }),
    enabled: Boolean(depId) && tab === "runs",
    placeholderData: keepPreviousData,
  });

  const checkNow = useMutation({
    mutationFn: () => driftApi.check(depId!),
    onSuccess: () => {
      notify("success", t("gateway.drift.checkDone"));
      void queryClient.invalidateQueries({ queryKey: ["gateway-drift"] });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const reconcile = useMutation({
    mutationFn: () => driftApi.reconcile(depId!),
    onSuccess: () => {
      notify("success", t("gateway.drift.reconcileDone"));
      onReconcileDone();
      queryClient.invalidateQueries({ queryKey: ["gateway-drift"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-reconcile-runs"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
    },
    onError: (err) => {
      onReconcileError();
      notify("error", errorMessage(err));
    },
  });

  const disposition = useMutation({
    mutationFn: ({ item, action }: { item: DriftItem; action: "accept" | "ignore" }) =>
      driftApi.createDisposition(depId!, {
        kind: item.kind,
        resourceId: item.resourceId,
        itemType: item.type,
        observedHash: item.observedHash ?? item.expectedHash ?? "",
        action,
        note: null,
        expiresAt: action === "ignore"
          ? new Date(Date.now() + 7 * 24 * 60 * 60 * 1000).toISOString()
          : null,
      }),
    onSuccess: () => {
      notify("success", t("gateway.drift.dispositionDone"));
      queryClient.invalidateQueries({ queryKey: ["gateway-drift"] });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const fix = useMutation({
    mutationFn: ({ item, deleteOrphan }: { item: DriftItem; deleteOrphan?: boolean }) =>
      driftApi.fix(depId!, {
        kind: item.kind,
        resourceId: item.resourceId,
        itemType: item.type,
        observedHash: item.observedHash ?? item.expectedHash ?? "",
        deleteOrphan,
      }),
    onSuccess: () => {
      notify("success", t("gateway.drift.fixDone"));
      onFixDone();
      queryClient.invalidateQueries({ queryKey: ["gateway-drift"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-reconcile-runs"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
    },
    onError: (err) => {
      onFixError();
      notify("error", errorMessage(err));
    },
  });

  return { reports, runs, checkNow, reconcile, disposition, fix };
}
