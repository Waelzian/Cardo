import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { deploymentsApi, driftApi, errorMessage, registryApi } from "@/panel/api";
import type { DriftCheck, GatewayRegistryEntry } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { RegistryDetailView } from "./RegistryDetailView";
import { RegistryFormDialog } from "./RegistryFormDialog";
import { RegistryListView } from "./RegistryListView";
import { CredentialsDialog } from "./CredentialsDialog";
import { DeploymentFormDialog } from "./DeploymentFormDialog";
import { DeploymentWizardDialog } from "./DeploymentWizardDialog";
import "../../identity/shared/IdentityWorkspace.css";
import "./RegistryPage.css";

const PAGE_SIZE = 25;
type View = { kind: "list" } | { kind: "detail"; id: string };

export function RegistryPage() {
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

  return (
    <div className="workspace-page" ref={pane} tabIndex={-1}>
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
            onEdit={() => setEditId(selected.id)}
            onEditRegistration={() => setFormOpen(true)}
            onCredentials={() => setCredentialsId(selected.id)}
            onOffline={() => setOfflineTarget(selected)}
            canPublish={canPublish}
          />
        ) : <DetailSkeleton label={t("common.loading")} />
      ) : waitingForDep ? (
        <DetailSkeleton label={t("common.loading")} />
      ) : (
        <RegistryListView
          summary={summary.data ?? { total: 0, managed: 0, external: 0, healthy: 0, attention: 0 }}
          rows={rows}
          total={list.data?.total ?? 0}
          loading={list.isLoading}
          error={list.isError}
          refreshing={list.isFetching || summary.isFetching}
          search={search}
          kind={kind}
          health={health}
          page={page}
          pageSize={PAGE_SIZE}
          onSearch={(value) => changeFilter(setSearch, value)}
          onKind={(value) => changeFilter(setKind, value)}
          onHealth={(value) => changeFilter(setHealth, value)}
          onRefresh={() => { void list.refetch(); void summary.refetch(); }}
          onRetry={() => { void list.refetch(); }}
          onSelect={(id) => move({ kind: "detail", id })}
          onPage={setPage}
          canWrite={canWrite}
          onCreate={() => setCreateOpen(true)}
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

      {createOpen ? (
        <DeploymentWizardDialog
          onClose={() => setCreateOpen(false)}
          onSaved={() => {
            setCreateOpen(false);
            invalidate();
          }}
        />
      ) : null}

      {editId && editDetail.data ? (
        <DeploymentFormDialog
          key={editDetail.data.summary.id}
          deployment={editDetail.data.summary}
          onClose={() => setEditId(null)}
          onSaved={() => {
            setEditId(null);
            invalidate();
            void detail.refetch();
          }}
        />
      ) : null}

      {credentialsId ? (
        <CredentialsDialog
          deploymentId={credentialsId}
          onClose={() => setCredentialsId(null)}
          onSaved={() => {
            setCredentialsId(null);
            invalidate();
          }}
        />
      ) : null}

      {offlineTarget ? (
        <ConfirmDialog
          title={t(offlineTarget.kind === "external"
            ? "gateway.environments.deregister"
            : "gateway.environments.offline")}
          message={t(offlineTarget.kind === "external"
            ? "gateway.environments.deregisterConfirm"
            : "gateway.environments.offlineConfirm")}
          confirmLabel={t(offlineTarget.kind === "external"
            ? "gateway.environments.deregister"
            : "gateway.environments.offline")}
          busy={offline.isPending}
          onConfirm={() => offline.mutate(offlineTarget.id)}
          onClose={() => setOfflineTarget(null)}
        />
      ) : null}

    </div>
  );
}
