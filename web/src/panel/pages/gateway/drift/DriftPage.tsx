import { useLayoutEffect, useRef, useState } from "react";
import type { DriftItem } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Summary } from "@/shared/components/layout/Summary";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useEnvironmentScope } from "@/panel/hooks/environmentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { DriftDetailView } from "./DriftDetailView";
import { DriftTable } from "./DriftTable";
import { ReconcileRunsTable } from "./ReconcileRunsTable";
import { useDriftQueries } from "./useDriftQueries";
import "../../identity/shared/IdentityWorkspace.css";

type Tab = "reports" | "runs";
type View = { kind: "list" } | { kind: "detail"; id: string };

export function DriftPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const envScope = useEnvironmentScope();
  const [tab, setTab] = useState<Tab>("reports");
  const [view, setView] = useState<View>({ kind: "list" });
  const [confirm, setConfirm] = useState(false);
  const [orphanItem, setOrphanItem] = useState<DriftItem | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);
  const canWrite = hasPermission(user, "gateway.write");
  const canPublish = hasPermission(user, "gateway.publish") && canWrite;
  const deployment = scope.deployments.find((item) => item.id === scope.depId) ?? null;
  const canReconcile = canPublish && deployment?.capabilities.reconcile !== false;
  const external = deployment?.kind === "external";

  const { reports, runs, checkNow, reconcile, disposition, fix } = useDriftQueries({
    depId: scope.depId,
    tab,
    onReconcileDone: () => setConfirm(false),
    onReconcileError: () => setConfirm(false),
    onFixDone: () => setOrphanItem(null),
    onFixError: () => setOrphanItem(null),
  });

  const rows = reports.data?.items ?? [];
  const selected = view.kind === "detail" ? rows.find((row) => row.id === view.id) ?? null : null;
  const openRows = rows.filter((row) => row.status === "open");
  const items = openRows.flatMap((row) => row.items);
  const open = openRows.length;
  const missing = items.filter((item) => item.type === "missing").length;
  const modified = items.filter((item) => item.type === "modified").length;
  const orphan = items.filter((item) => item.type === "orphan").length;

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
    setView(next);
  }

  function changeTab(next: Tab) {
    setTab(next);
    setView({ kind: "list" });
  }

  if (!scope.depId) {
    return (
      <div className="workspace-page">
        <WorkspaceHeading title={t("gateway.drift.title")} description={t("gateway.drift.subtitle")} />
        {scope.loading ? <SummarySkeleton label={t("common.loading")} cells={2} /> : <GatewayScopeEmpty />}
      </div>
    );
  }

  const summary = [
    { label: t("gateway.drift.status.open"), value: open },
    { label: t("gateway.drift.item.missing"), value: missing },
    { label: t("gateway.drift.item.modified"), value: modified },
    { label: t("gateway.drift.item.orphan"), value: orphan },
  ];
  const tabs = [
    { key: "reports" as const, label: t("gateway.drift.tab.reports"), count: reports.data?.total },
    { key: "runs" as const, label: t("gateway.drift.tab.runs"), count: runs.data?.total },
  ];

  return (
    <div className="workspace-page" ref={pane} tabIndex={-1}>
      {view.kind === "detail" && selected ? (
        <DriftDetailView
          key={selected.id}
          report={selected}
          canPublish={canReconcile}
          canDisposition={canWrite}
          externalNotice={external ? t("gateway.drift.externalNotice") : null}
          reconciling={reconcile.isPending}
          onBack={() => move({ kind: "list" })}
          onReconcile={() => setConfirm(true)}
          onFix={(item) => fix.mutate({ item })}
          onAccept={(item) => disposition.mutate({ item, action: "accept" })}
          onIgnore={(item) => disposition.mutate({ item, action: "ignore" })}
          onDeleteOrphan={setOrphanItem}
        />
      ) : (
        <>
          <WorkspaceHeading
            title={t("gateway.drift.title")}
            description={t("gateway.drift.subtitle")}
            actions={
              canWrite ? (
                <Button variant="secondary" busy={checkNow.isPending} onClick={() => checkNow.mutate()}>
                  {t("gateway.drift.checkNow")}
                </Button>
              ) : null
            }
          />
          {envScope.current ? (
            <p className="f-notice" role="note">
              {t("gateway.scope.driftBanner", { project: envScope.current.projectName, env: envScope.current.name })}
            </p>
          ) : null}
          {external ? <p className="f-notice" role="note">{t("gateway.drift.externalNotice")}</p> : null}
          <Summary items={summary} name="gateway-drift" />
          <FocusTabs items={tabs} value={tab} onChange={changeTab} ariaLabel={t("gateway.drift.title")} />

          {tab === "reports" ? (
            reports.isError && !reports.data ? (
              <div className="f-load-error" role="alert">
                <h2>{t("gateway.drift.loadError")}</h2>
                <p>{t("common.loadFailed")}</p>
                <Button size="small" onClick={() => { void reports.refetch(); }}>{t("common.retry")}</Button>
              </div>
            ) : reports.isLoading ? (
              <TableSkeleton label={t("common.loading")} columns={4} rows={4} />
            ) : (
              <DriftTable rows={rows} onSelect={(id) => move({ kind: "detail", id })} />
            )
          ) : runs.isError && !runs.data ? (
            <div className="f-load-error" role="alert">
              <h2>{t("gateway.drift.loadError")}</h2>
              <p>{t("common.loadFailed")}</p>
              <Button size="small" onClick={() => { void runs.refetch(); }}>{t("common.retry")}</Button>
            </div>
          ) : runs.isLoading ? (
            <TableSkeleton label={t("common.loading")} columns={4} rows={4} />
          ) : (
            <ReconcileRunsTable rows={runs.data?.items ?? []} />
          )}
        </>
      )}

      {orphanItem ? (
        <ConfirmDialog
          title={t("gateway.drift.action.deleteOrphan")}
          message={t("gateway.drift.deleteOrphanConfirm")}
          busy={fix.isPending}
          onConfirm={() => fix.mutate({ item: orphanItem, deleteOrphan: true })}
          onClose={() => setOrphanItem(null)}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={t("gateway.drift.reconcile")}
          message={t("gateway.drift.reconcileConfirm")}
          busy={reconcile.isPending}
          onConfirm={() => reconcile.mutate()}
          onClose={() => setConfirm(false)}
        />
      ) : null}
    </div>
  );
}
