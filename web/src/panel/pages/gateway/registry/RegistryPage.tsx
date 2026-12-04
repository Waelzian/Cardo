import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLayoutEffect, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { deploymentsApi, driftApi, environmentsApi, errorMessage, registryApi } from "@/panel/api";
import type { DriftCheck, GatewayRegistryEntry } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { RegistryDetailView } from "./RegistryDetailView";
import { RegistryFormDialog } from "./RegistryFormDialog";
import { RegistryListView } from "./RegistryListView";
import "../../identity/shared/IdentityWorkspace.css";
import "./RegistryPage.css";

const PAGE_SIZE = 25;
type View = { kind: "list" } | { kind: "detail"; id: string };

export function RegistryPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [search, setSearch] = useState("");
  const [environmentId, setEnvironmentId] = useState("");
  const [kind, setKind] = useState("");
  const [health, setHealth] = useState("");
  const [page, setPage] = useState(1);
  const [view, setView] = useState<View>({ kind: "list" });
  const [formOpen, setFormOpen] = useState(false);
  const [checkResult, setCheckResult] = useState<DriftCheck | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "gateway.write");
  const detailId = view.kind === "detail" ? view.id : null;

  const environments = useQuery({
    queryKey: ["gateway-environments", "registry"],
    queryFn: () => environmentsApi.list({ pageSize: 100 }),
    staleTime: 30_000,
  });
  const summary = useQuery({
    queryKey: ["gateway-registry-summary"],
    queryFn: registryApi.summary,
    staleTime: 15_000,
  });
  const list = useQuery({
    queryKey: ["gateway-registry", environmentId, kind, health, debounced, page],
    queryFn: () => registryApi.list({
      environmentId: environmentId || undefined,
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

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-registry"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-registry-summary"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-registry-item"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-environments"] });
  };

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

  function openInEnvironment(entry: GatewayRegistryEntry) {
    navigate(`/gateway/environments?env=${entry.environmentId}&dep=${entry.id}&open=deployment`);
  }

  const rows = list.data?.items ?? [];
  const selected = detail.data ?? null;

  return (
    <div className="identity-workspace" ref={pane} tabIndex={-1}>
      {view.kind === "detail" ? (
        detail.isError ? (
          <div className="f-load-error" role="alert">
            <h2>{t("gateway.registry.loadError")}</h2>
            <p>{t("common.loadFailed")}</p>
            <Button size="small" onClick={() => { void detail.refetch(); }}>{t("common.retry")}</Button>
          </div>
        ) : selected ? (
          <RegistryDetailView
            key={selected.id}
            entry={selected}
            canWrite={canWrite}
            probing={probe.isPending && probe.variables === selected.id}
            checking={check.isPending && check.variables === selected.id}
            checkResult={checkResult}
            onBack={() => move({ kind: "list" })}
            onProbe={() => probe.mutate(selected.id)}
            onCheckDrift={() => check.mutate(selected.id)}
            onEdit={() => setFormOpen(true)}
            onOpenInEnvironment={() => openInEnvironment(selected)}
          />
        ) : <DetailSkeleton label={t("common.loading")} />
      ) : (
        <RegistryListView
          summary={summary.data ?? { total: 0, managed: 0, external: 0, healthy: 0, attention: 0 }}
          rows={rows}
          total={list.data?.total ?? 0}
          loading={list.isLoading}
          error={list.isError}
          refreshing={list.isFetching || summary.isFetching}
          search={search}
          environmentId={environmentId}
          kind={kind}
          health={health}
          environments={environments.data?.items ?? []}
          page={page}
          pageSize={PAGE_SIZE}
          onSearch={(value) => changeFilter(setSearch, value)}
          onEnvironment={(value) => changeFilter(setEnvironmentId, value)}
          onKind={(value) => changeFilter(setKind, value)}
          onHealth={(value) => changeFilter(setHealth, value)}
          onRefresh={() => { void list.refetch(); void summary.refetch(); }}
          onRetry={() => { void list.refetch(); }}
          onSelect={(id) => move({ kind: "detail", id })}
          onPage={setPage}
        />
      )}

      {formOpen && selected ? (
        <RegistryFormDialog
          entry={selected}
          onClose={() => setFormOpen(false)}
          onSaved={() => {
            setFormOpen(false);
            invalidate();
            void detail.refetch();
          }}
        />
      ) : null}
    </div>
  );
}
