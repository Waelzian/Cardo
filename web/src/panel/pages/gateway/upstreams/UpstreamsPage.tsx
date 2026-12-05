import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useLayoutEffect, useRef, useState } from "react";
import { clustersApi, errorMessage } from "@/panel/api";
import type { Destination, UpstreamCluster } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Pagination } from "@/shared/components/layout/Pagination";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton, SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { DestinationDialog } from "./DestinationDialog";
import { UpstreamDetailView } from "./UpstreamDetailView";
import { UpstreamFormDialog } from "./UpstreamFormDialog";
import { UpstreamsTable } from "./UpstreamsTable";
import "../../identity/shared/IdentityWorkspace.css";

const PAGE_SIZE = 25;
type View = { kind: "list" } | { kind: "detail"; id: string };
type Confirm =
  | { kind: "cluster"; cluster: UpstreamCluster }
  | { kind: "destination"; destination: Destination };

export function UpstreamsPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [view, setView] = useState<View>({ kind: "list" });
  const [form, setForm] = useState<{ cluster: UpstreamCluster | null } | null>(null);
  const [destinationForm, setDestinationForm] = useState<{ destination: Destination | null } | null>(null);
  const [confirm, setConfirm] = useState<Confirm | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);
  const returnTargetId = useRef<string | null>(null);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "gateway.write");

  const list = useQuery({
    queryKey: ["gateway-clusters", scope.depId, debounced, page],
    queryFn: () => clustersApi.list(scope.depId!, {
      search: debounced || undefined,
      page,
      pageSize: PAGE_SIZE,
    }),
    enabled: Boolean(scope.depId),
    placeholderData: keepPreviousData,
  });

  const detailId = view.kind === "detail" ? view.id : null;
  const detail = useQuery({
    queryKey: ["gateway-cluster", detailId],
    queryFn: () => clustersApi.get(detailId!),
    enabled: Boolean(detailId),
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-clusters"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-cluster"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
  };

  const remove = useMutation({
    mutationFn: () => confirm?.kind === "cluster"
      ? clustersApi.remove(confirm.cluster.id)
      : clustersApi.removeDestination((confirm as { destination: Destination }).destination.id),
    onSuccess: () => {
      notify("success", t(confirm?.kind === "cluster"
        ? "gateway.upstreams.deleted"
        : "gateway.upstreams.destinationDeleted"));
      const wasCluster = confirm?.kind === "cluster";
      setConfirm(null);
      invalidate();
      if (wasCluster && view.kind === "detail") move({ kind: "list" });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  useLayoutEffect(() => {
    if (!moveFocus.current || !pane.current) return;
    moveFocus.current = false;
    const main = pane.current.closest("main");
    if (main) main.scrollTop = view.kind === "list" ? listScroll.current : 0;
    const target = view.kind === "list" && returnTargetId.current
      ? document.getElementById(returnTargetId.current) : null;
    (target ?? pane.current).focus({ preventScroll: true });
  }, [view]);

  function move(next: View) {
    const main = pane.current?.closest("main");
    if (view.kind === "list" && next.kind !== "list") listScroll.current = main?.scrollTop ?? 0;
    moveFocus.current = true;
    setView(next);
  }

  function openDetail(id: string) {
    returnTargetId.current = `upstream-${id}`;
    move({ kind: "detail", id });
  }

  if (!scope.depId) {
    return (
      <div className="workspace-page">
        <WorkspaceHeading title={t("gateway.upstreams.title")} description={t("gateway.upstreams.subtitle")} />
        {scope.loading ? <SummarySkeleton label={t("common.loading")} cells={2} /> : <GatewayScopeEmpty />}
      </div>
    );
  }

  const rows = list.data?.items ?? [];
  const totalDestinations = rows.reduce((sum, row) => sum + row.destinations.length, 0);
  const activeDestinations = rows.reduce(
    (sum, row) => sum + row.destinations.filter((item) => item.enabled).length,
    0,
  );
  const summary = [
    { label: t("gateway.upstreams.title"), value: list.data?.total ?? "—" },
    { label: t("gateway.upstreams.destinations.title"), value: totalDestinations },
    { label: t("status.active"), value: activeDestinations },
    { label: t("status.disabled"), value: totalDestinations - activeDestinations },
  ];

  return (
    <div className="workspace-page" ref={pane} tabIndex={-1}>
      {view.kind === "detail" ? (
        detail.isError ? (
          <div className="f-load-error" role="alert">
            <h2>{t("gateway.upstreams.loadError")}</h2>
            <p>{t("common.loadFailed")}</p>
            <Button size="small" onClick={() => { void detail.refetch(); }}>{t("common.retry")}</Button>
          </div>
        ) : detail.data ? (
          <UpstreamDetailView
            key={detail.data.id}
            cluster={detail.data}
            canWrite={canWrite}
            onBack={() => move({ kind: "list" })}
            onEdit={() => setForm({ cluster: detail.data })}
            onDelete={() => setConfirm({ kind: "cluster", cluster: detail.data })}
            onAddDestination={() => setDestinationForm({ destination: null })}
            onEditDestination={(destination) => setDestinationForm({ destination })}
            onDeleteDestination={(destination) => setConfirm({ kind: "destination", destination })}
          />
        ) : <DetailSkeleton label={t("common.loading")} />
      ) : (
        <>
          <WorkspaceHeading
            title={t("gateway.upstreams.title")}
            description={t("gateway.upstreams.subtitle")}
            actions={canWrite && (
              <Button variant="primary" onClick={() => setForm({ cluster: null })}>
                <Plus size={17} aria-hidden="true" />{t("gateway.upstreams.new")}
              </Button>
            )}
          />
          <dl className="f-summary">
            {summary.map((item) => <div key={item.label}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}
          </dl>
          <div className="workspace-toolbar">
            <Input type="search" value={search} placeholder={t("common.search")}
              aria-label={t("common.search")}
              onChange={(event) => { setSearch(event.target.value); setPage(1); }} />
            <span className="workspace-toolbar-count">{list.data?.total ?? 0} {t("gateway.upstreams.title")}</span>
          </div>
          <section aria-label={t("gateway.upstreams.title")} aria-busy={list.isFetching}>
            {list.isLoading ? (
              <TableSkeleton label={t("common.loading")} columns={4} />
            ) : list.isError && rows.length === 0 ? (
              <div className="f-load-error" role="alert">
                <h2>{t("gateway.upstreams.loadError")}</h2>
                <p>{t("common.loadFailed")}</p>
                <Button size="small" onClick={() => { void list.refetch(); }}>{t("common.retry")}</Button>
              </div>
            ) : (
              <UpstreamsTable rows={rows} onSelect={openDetail} />
            )}
            {list.data && list.data.total > PAGE_SIZE && (
              <div className="workspace-list-foot">
                <Pagination page={page} pageSize={PAGE_SIZE} total={list.data.total} onPage={setPage} />
              </div>
            )}
          </section>
        </>
      )}

      {form && scope.depId ? (
        <UpstreamFormDialog
          deploymentId={scope.depId}
          cluster={form.cluster}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            invalidate();
            move({ kind: "detail", id: saved.id });
          }}
        />
      ) : null}

      {destinationForm && detail.data ? (
        <DestinationDialog
          clusterId={detail.data.id}
          destination={destinationForm.destination}
          onClose={() => setDestinationForm(null)}
          onSaved={() => {
            setDestinationForm(null);
            invalidate();
          }}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={t("common.delete")}
          message={t(confirm.kind === "cluster"
            ? "gateway.upstreams.deleteConfirm"
            : "gateway.upstreams.destinations.deleteConfirm")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate()}
          onClose={() => setConfirm(null)}
        />
      ) : null}
    </div>
  );
}
