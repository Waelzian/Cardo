import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, ArrowUpRight, Plus } from "lucide-react";
import { useLayoutEffect, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { applicationsApi, clustersApi, errorMessage, routesApi } from "@/panel/api";
import type { GatewayRoute } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Pagination } from "@/shared/components/layout/Pagination";
import { Summary } from "@/shared/components/layout/Summary";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton, SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { LoadError } from "@/shared/components/ui/LoadError";
import { useToast } from "@/shared/components/ui/Toast";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { RouteFormWorkspace } from "./RouteFormWorkspace";
import { RouteLeaf } from "./RouteLeaf";
import { RouteSimulatorDialog } from "./RouteSimulatorDialog";
import { RoutesTable } from "./RoutesTable";
import { RoutesToolbar } from "./RoutesToolbar";
import "./RoutesWorkspace.css";

const PAGE_SIZE = 25;
type View = { kind: "list" } | { kind: "detail"; id: string } | { kind: "editor"; route: GatewayRoute | null };

export function RoutesPage() {
  const { t } = useI18n();
  const scope = useDeploymentScope();
  if (!scope.depId) {
    return (
      <div className="routes-workspace">
        <WorkspaceHeading title={t("gateway.routes.title")} description={t("gateway.routes.subtitle")} />
        {scope.loading ? <SummarySkeleton label={t("common.loading")} cells={2} /> : <GatewayScopeEmpty />}
      </div>
    );
  }
  const identityMode =
    scope.deployments.find((deployment) => deployment.id === scope.depId)?.identityMode ?? "cardo";

  return (
    <RoutesWorkspace
      key={scope.depId}
      deploymentId={scope.depId}
      identityMode={identityMode}
    />
  );
}

function RoutesWorkspace({
  deploymentId,
  identityMode,
}: {
  deploymentId: string;
  identityMode: "cardo" | "native" | "hybrid";
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const client = useQueryClient();
  const [search, setSearch] = useState("");
  const [applicationId, setApplicationId] = useState("all");
  const [kind, setKind] = useState("all");
  const [page, setPage] = useState(1);
  const [params] = useSearchParams();
  const initialRouteId = params.get("routeId");
  const [selectedId, setSelectedId] = useState<string | null>(initialRouteId);
  const [view, setView] = useState<View>(
    initialRouteId ? { kind: "detail", id: initialRouteId } : { kind: "list" },
  );
  const [confirm, setConfirm] = useState<GatewayRoute | null>(null);
  const [simulatorOpen, setSimulatorOpen] = useState(false);
  const pane = useRef<HTMLDivElement>(null);
  const returnTargetId = useRef<string | null>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "gateway.write");

  const applications = useQuery({ queryKey: ["gateway-applications", "options", deploymentId],
    queryFn: () => applicationsApi.list(deploymentId, { pageSize: 100 }), staleTime: 30_000 });
  const clusters = useQuery({ queryKey: ["gateway-clusters", "options", deploymentId],
    queryFn: () => clustersApi.list(deploymentId, { pageSize: 100 }), staleTime: 30_000 });
  const list = useQuery({
    queryKey: ["gateway-routes", deploymentId, applicationId, kind, debounced, page],
    queryFn: () => routesApi.list(deploymentId, {
      applicationId: applicationId === "all" ? undefined : applicationId,
      kind: kind === "all" ? undefined : kind,
      search: debounced || undefined, page, pageSize: PAGE_SIZE,
    }),
    placeholderData: keepPreviousData,
  });
  const detailId = view.kind === "detail" ? view.id : null;
  const detail = useQuery({ queryKey: ["gateway-route", detailId], queryFn: () => routesApi.get(detailId!), enabled: Boolean(detailId) });

  function move(next: View) {
    const main = pane.current?.closest("main");
    if (view.kind === "list" && next.kind !== "list") listScroll.current = main?.scrollTop ?? 0;
    moveFocus.current = true;
    setView(next);
  }

  useLayoutEffect(() => {
    if (!moveFocus.current || !pane.current) return;
    moveFocus.current = false;
    const main = pane.current.closest("main");
    if (main) main.scrollTop = view.kind === "list" ? listScroll.current : 0;
    const target = view.kind === "list" && returnTargetId.current
      ? document.getElementById(returnTargetId.current) : null;
    (target ?? pane.current).focus({ preventScroll: true });
  }, [view]);

  function invalidateDrafts() {
    void client.invalidateQueries({ queryKey: ["gateway-routes"] });
    void client.invalidateQueries({ queryKey: ["gateway-deployments"] });
    void client.invalidateQueries({ queryKey: ["gateway-changeset"] });
  }

  const remove = useMutation({
    mutationFn: (id: string) => routesApi.remove(id),
    onSuccess: () => {
      notify("success", t("gateway.routes.deleted"));
      setConfirm(null);
      setSelectedId(null);
      returnTargetId.current = null;
      move({ kind: "list" });
      invalidateDrafts();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });
  const rows = list.data?.items ?? [];
  const total = list.data?.total ?? 0;
  const canCreate = canWrite && Boolean(applications.data?.items.length && clusters.data?.items.length);
  const changes = `/gateway/releases?dep=${deploymentId}`;
  const counts = [
    [t("gateway.routes.title"), list.data ? total : "—"],
    [t("gateway.routes.summary.pageBearer"), rows.filter((row) => row.protection === "bearer").length],
    [t("gateway.routes.summary.pageApiKey"), rows.filter((row) => row.protection === "api_key").length],
    [t("gateway.routes.summary.pageNative"), rows.filter((row) => row.protection === "native").length],
    [t("gateway.routes.summary.pageStream"), rows.filter((row) => row.kind === "stream").length],
  ] as const;

  function create() {
    returnTargetId.current = "routes-create";
    move({ kind: "editor", route: null });
  }

  return (
    <div className="routes-workspace" ref={pane} tabIndex={-1}>
      {view.kind === "list" ? (
        <>
          <WorkspaceHeading
            title={t("gateway.routes.title")}
            description={`${t("gateway.routes.subtitle")} · ${t(
              identityMode === "cardo"
                ? "gateway.security.modeCardo"
                : identityMode === "native"
                  ? "gateway.security.modeNative"
                  : "gateway.security.modeHybrid",
            )}`}
            actions={<>
            <Button variant="secondary" onClick={() => setSimulatorOpen(true)} disabled={rows.length === 0}>
              {t("gateway.routes.sim.open")}
            </Button>
            <Link className="f-button f-button--quiet" to={changes}>
              {t("gateway.routes.reviewChanges")}<ArrowUpRight size={16} aria-hidden="true" />
            </Link>
            {canCreate && <Button id="routes-create" variant="primary" onClick={create}>
              <Plus size={17} aria-hidden="true" />{t("gateway.routes.new")}
            </Button>}
          </>} />
          <Summary
            items={counts.map(([label, value]) => ({ label, value }))}
            name="gateway-routes"
          />
          <section aria-label={t("gateway.routes.title")} aria-busy={list.isFetching}>
            <RoutesToolbar search={search} onSearch={(value) => { setSearch(value); setPage(1); }}
              applicationId={applicationId} onApplicationId={(value) => { setApplicationId(value); setPage(1); }}
              applications={applications.data?.items ?? []} kind={kind} onKind={(value) => { setKind(value); setPage(1); }} total={total} />
            {list.isError && rows.length === 0 ? (
              <LoadError title={t("gateway.routes.loadError")} message={errorMessage(list.error)} onRetry={() => { void list.refetch(); }} />
            ) : list.isLoading && rows.length === 0 ? <TableSkeleton label={t("common.loading")} columns={5} rows={5} /> : (
              <RoutesTable rows={rows} selectedId={selectedId} onSelect={(id) => {
                setSelectedId(id); returnTargetId.current = `route-${id}`; move({ kind: "detail", id });
              }} onCreate={canCreate ? create : undefined} />
            )}
            {total > PAGE_SIZE && <div className="routes-list-foot"><Pagination page={page} pageSize={PAGE_SIZE} total={total} onPage={setPage} /></div>}
          </section>
        </>
      ) : view.kind === "detail" ? (
        <>
          <Button size="small" variant="quiet" onClick={() => move({ kind: "list" })}>
            <ArrowLeft size={16} aria-hidden="true" />{t("gateway.routes.backToList")}
          </Button>
          {detail.isError ? <LoadError title={t("gateway.routes.detailError")} message={errorMessage(detail.error)}
            onRetry={() => { void detail.refetch(); }} />
            : detail.data ? <RouteLeaf key={detail.data.id} route={detail.data} canWrite={canWrite}
              onEdit={() => move({ kind: "editor", route: detail.data })} onDelete={() => setConfirm(detail.data)} />
              : <DetailSkeleton label={t("common.loading")} />}
        </>
      ) : (
        <RouteFormWorkspace
          deploymentId={deploymentId}
          identityMode={identityMode}
          route={view.route}
          applications={applications.data?.items ?? []}
          clusters={clusters.data?.items ?? []}
          onClose={() => move({ kind: "list" })}
          onSaved={(saved) => {
            setSelectedId(saved.id);
            move({ kind: "list" });
            invalidateDrafts();
            void client.invalidateQueries({ queryKey: ["gateway-route", saved.id] });
            void client.invalidateQueries({ queryKey: ["gateway-consumers"] });
            void client.invalidateQueries({ queryKey: ["gateway-consumer-groups"] });
          }}
        />
      )}
      {confirm && (
        <ConfirmDialog title={t("common.delete")} message={t("gateway.routes.deleteConfirm")} busy={remove.isPending}
          onConfirm={() => remove.mutate(confirm.id)} onClose={() => setConfirm(null)} />
      )}
      {simulatorOpen && (
        <RouteSimulatorDialog
          deploymentId={deploymentId}
          routes={rows}
          onOpenRoute={(id) => {
            setSelectedId(id);
            returnTargetId.current = `route-${id}`;
            move({ kind: "detail", id });
          }}
          onClose={() => setSimulatorOpen(false)}
        />
      )}
    </div>
  );
}
