import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { deploymentsApi, driftApi, errorMessage, registryApi } from "@/panel/api";
import type { DriftCheck, GatewayRegistryEntry } from "@/shared/api/types";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";

export const PAGE_SIZE = 25;
type View = { kind: "list" } | { kind: "detail"; id: string };

export function useRegistryPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const queryClient = useQueryClient();
  const [search, setSearch] = useState("");
  const [kind, setKind] = useState("");
  const [health, setHealth] = useState("");
  const [page, setPage] = useState(1);
  const [view, setView] = useState<View>({ kind: "list" });
  const [formOpen, setFormOpen] = useState(false);
  const [createOpen, setCreateOpen] = useState(false);
  const [editId, setEditId] = useState<string | null>(null);
  const [credentialsId, setCredentialsId] = useState<string | null>(null);
  const [grantsTarget, setGrantsTarget] = useState<{ id: string; name: string } | null>(null);
  const [offlineTarget, setOfflineTarget] = useState<GatewayRegistryEntry | null>(null);
  const [checkResult, setCheckResult] = useState<DriftCheck | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);
  const handledDep = useRef<string | null>(null);
  const [params, setParams] = useSearchParams();
  const depParam = params.get("dep");
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "gateway.write");
  const canPublish = hasPermission(user, "gateway.publish");
  const canManageGrants = hasPermission(user, "platform.admin");
  const detailId = view.kind === "detail" ? view.id : null;

  const summary = useQuery({
    queryKey: ["gateway-registry-summary"],
    queryFn: registryApi.summary,
    staleTime: 15_000,
  });
  const list = useQuery({
    queryKey: ["gateway-registry", kind, health, debounced, page],
    queryFn: () => registryApi.list({
      kind: kind || undefined,
      health: health || undefined,
      search: debounced || undefined,
      page,
      pageSize: PAGE_SIZE,
    }),
    staleTime: 15_000,
  });
  const detail = useQuery({
    queryKey: ["gateway-registry-item", detailId],
    queryFn: () => registryApi.get(detailId!),
    enabled: Boolean(detailId),
    staleTime: 10_000,
  });

  const editDetail = useQuery({
    queryKey: ["gateway-deployment-edit", editId],
    queryFn: () => deploymentsApi.get(editId!),
    enabled: Boolean(editId),
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-registry"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-registry-summary"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-registry-item"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-deployment-edit"] });
  };

  const offline = useMutation({
    mutationFn: (id: string) => deploymentsApi.offline(id),
    onSuccess: () => {
      notify("success", t(offlineTarget?.kind === "external"
        ? "gateway.environments.deregisterDone"
        : "gateway.environments.offlineDone"));
      setOfflineTarget(null);
      setView({ kind: "list" });
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const probe = useMutation({
    mutationFn: (id: string) => deploymentsApi.probe(id),
    onSuccess: (result) => {
      notify("success", t("gateway.registry.probeDone", { status: result.healthStatus }));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const check = useMutation({
    mutationFn: (id: string) => driftApi.check(id),
    onSuccess: (result) => {
      setCheckResult(result);
      notify(result.ok ? "success" : "error", result.ok
        ? (result.hasDrift ? t("gateway.registry.detail.driftFound") : t("gateway.registry.detail.noDrift"))
        : result.error ?? t("gateway.registry.detail.checkFailed"));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  // Deep link from an app deployment (?dep=<gatewayDeploymentId>): match the entry
  // once the list loads, then drop the query so the internal view stays in charge.
  useEffect(() => {
    if (!depParam || handledDep.current === depParam) return;
    if (!list.data && !list.isError) return;
    handledDep.current = depParam;
    const match = list.data?.items.find((item) => item.id === depParam);
    if (match) {
      setCheckResult(null);
      setView({ kind: "detail", id: match.id });
    }
    const next = new URLSearchParams(params);
    next.delete("dep");
    setParams(next, { replace: true });
  }, [depParam, list.data, list.isError, params, setParams]);

  useLayoutEffect(() => {
    if (!moveFocus.current || !pane.current) return;
    moveFocus.current = false;
    const main = pane.current.closest("main");
    if (main) main.scrollTop = view.kind === "list" ? listScroll.current : 0;
    pane.current.focus({ preventScroll: true });
  }, [view]);

  function move(next: View) {
    const main = pane.current?.closest("main");
    if (view.kind === "list" && next.kind !== "list") listScroll.current = main?.scrollTop ?? 0;
    moveFocus.current = true;
    setCheckResult(null);
    setView(next);
  }

  function changeFilter(setter: (value: string) => void, value: string) {
    setter(value);
    setPage(1);
    setView({ kind: "list" });
  }

  const rows = list.data?.items ?? [];
  const selected = detail.data ?? null;
  const waitingForDep =
    Boolean(depParam) && view.kind === "list" && handledDep.current !== depParam;

  return {
    t,
    pane,
    search,
    setSearch,
    kind,
    setKind,
    health,
    setHealth,
    page,
    setPage,
    view,
    formOpen,
    setFormOpen,
    createOpen,
    setCreateOpen,
    editId,
    setEditId,
    credentialsId,
    setCredentialsId,
    grantsTarget,
    setGrantsTarget,
    offlineTarget,
    setOfflineTarget,
    checkResult,
    canWrite,
    canPublish,
    canManageGrants,
    summary,
    list,
    detail,
    editDetail,
    offline,
    probe,
    check,
    move,
    changeFilter,
    rows,
    selected,
    waitingForDep,
    invalidate,
    refetchDetail: () => { void detail.refetch(); },
  };
}
