import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useLayoutEffect, useRef, useState } from "react";
import { applicationsApi, errorMessage } from "@/panel/api";
import type { GatewayApplication } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Pagination } from "@/shared/components/layout/Pagination";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton, SummarySkeleton } from "@/shared/components/ui/Feedback";
import { Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { ApplicationDetailView } from "./ApplicationDetailView";
import { ApplicationFormDialog } from "./ApplicationFormDialog";
import { ApplicationsTable } from "./ApplicationsTable";
import "../../identity/shared/IdentityWorkspace.css";

const PAGE_SIZE = 25;
type View = { kind: "list" } | { kind: "detail"; id: string };

export function ApplicationsPage() {
  const { t } = useI18n();
  const scope = useDeploymentScope();

  if (!scope.depId) {
    return (
      <div className="identity-workspace">
        <WorkspaceHeading title={t("gateway.applications.title")} description={t("gateway.applications.subtitle")} />
        {scope.loading ? <SummarySkeleton label={t("common.loading")} cells={2} /> : <GatewayScopeEmpty />}
      </div>
    );
  }

  return <ApplicationsWorkspace key={scope.depId} deploymentId={scope.depId} />;
}

function ApplicationsWorkspace({ deploymentId }: { deploymentId: string }) {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "gateway.write");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [view, setView] = useState<View>({ kind: "list" });
  const [form, setForm] = useState<{ application: GatewayApplication | null } | null>(null);
  const [confirm, setConfirm] = useState<GatewayApplication | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);
  const returnTargetId = useRef<string | null>(null);
  const debounced = useDebouncedValue(search.trim(), 250);

  const list = useQuery({
    queryKey: ["gateway-applications", deploymentId, debounced, page],
    queryFn: () => applicationsApi.list(deploymentId, {
      search: debounced || undefined,
      page,
      pageSize: PAGE_SIZE,
    }),
    placeholderData: keepPreviousData,
  });

  const detailId = view.kind === "detail" ? view.id : null;
  const detail = useQuery({
    queryKey: ["gateway-application", detailId],
    queryFn: () => applicationsApi.get(detailId!),
    enabled: Boolean(detailId),
  });

  const remove = useMutation({
    mutationFn: (id: string) => applicationsApi.remove(id),
    onSuccess: () => {
      notify("success", t("gateway.applications.deleted"));
      setConfirm(null);
      queryClient.invalidateQueries({ queryKey: ["gateway-applications"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
      queryClient.invalidateQueries({ queryKey: ["overview"] });
      if (view.kind === "detail") move({ kind: "list" });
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
    returnTargetId.current = `application-${id}`;
    move({ kind: "detail", id });
  }

  const rows = list.data?.items ?? [];
  const total = list.data?.total ?? 0;
  const bound = rows.filter((row) => row.resourceIdentifier).length;
  const disabled = rows.filter((row) => !row.enabled).length;
  const routes = rows.reduce((sum, row) => sum + row.routeCount, 0);
  const summary = [
    { label: t("gateway.applications.title"), value: list.data?.total ?? "—" },
    { label: t("gateway.applications.table.resource"), value: bound },
    { label: t("gateway.applications.table.routes"), value: routes },
    { label: t("status.disabled"), value: disabled },
  ];

  return (
    <div className="identity-workspace" ref={pane} tabIndex={-1}>
      {view.kind === "detail" ? (
        detail.isError ? (
          <div className="f-load-error" role="alert">
            <h2>{t("gateway.applications.loadError")}</h2>
            <p>{t("common.loadFailed")}</p>
            <Button size="small" onClick={() => { void detail.refetch(); }}>{t("common.retry")}</Button>
          </div>
        ) : detail.data ? (
          <ApplicationDetailView
            key={detail.data.id}
            application={detail.data}
            canWrite={canWrite}
            onBack={() => move({ kind: "list" })}
            onEdit={() => setForm({ application: detail.data })}
            onDelete={() => setConfirm(detail.data)}
          />
        ) : <DetailSkeleton label={t("common.loading")} />
      ) : (
        <>
          <WorkspaceHeading
            title={t("gateway.applications.title")}
            description={t("gateway.applications.subtitle")}
            actions={canWrite && (
              <Button variant="primary" onClick={() => setForm({ application: null })}>
                <Plus size={17} aria-hidden="true" />{t("gateway.applications.new")}
              </Button>
            )}
          />
          <dl className="f-summary">
            {summary.map((item) => <div key={item.label}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}
          </dl>
          <div className="identity-toolbar">
            <Input
              type="search"
              value={search}
              placeholder={t("common.search")}
              aria-label={t("common.search")}
              onChange={(event) => { setSearch(event.target.value); setPage(1); }}
            />
            <span className="identity-toolbar-count">{total} {t("gateway.applications.title")}</span>
          </div>
          <section aria-label={t("gateway.applications.title")} aria-busy={list.isFetching}>
            <ApplicationsTable
              rows={rows}
              loading={list.isLoading}
              error={list.isError && rows.length === 0}
              onRetry={() => { void list.refetch(); }}
              onSelect={openDetail}
              onCreate={canWrite ? () => setForm({ application: null }) : undefined}
            />
            {total > PAGE_SIZE && (
              <div className="identity-list-foot">
                <Pagination page={page} pageSize={PAGE_SIZE} total={total} onPage={setPage} />
              </div>
            )}
          </section>
        </>
      )}

      {form ? (
        <ApplicationFormDialog
          deploymentId={deploymentId}
          application={form.application}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            queryClient.invalidateQueries({ queryKey: ["gateway-applications"] });
            queryClient.invalidateQueries({ queryKey: ["gateway-application", saved.id] });
            queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
            move({ kind: "detail", id: saved.id });
          }}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={t("common.delete")}
          message={t("gateway.applications.deleteConfirm")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(confirm.id)}
          onClose={() => setConfirm(null)}
        />
      ) : null}
    </div>
  );
}
