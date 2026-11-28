import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { driftApi, errorMessage } from "@/api";
import type { DriftItem } from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { Tabs } from "@/components/layout/Tabs";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useDeploymentScope } from "@/hooks/deploymentScope";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { DriftLeaf } from "./DriftLeaf";
import { DriftTable } from "./DriftTable";
import { ReconcileRunsTable } from "./ReconcileRunsTable";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";

type Tab = "reports" | "runs";

export function DriftPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<Tab>("reports");
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [confirm, setConfirm] = useState(false);
  const [orphanItem, setOrphanItem] = useState<DriftItem | null>(null);
  const canPublish =
    hasPermission(user, "gateway.publish") && hasPermission(user, "gateway.write");

  const reports = useQuery({
    queryKey: ["gateway-drift", scope.depId],
    queryFn: () => driftApi.list(scope.depId!, { pageSize: 100 }),
    enabled: Boolean(scope.depId) && tab === "reports",
    refetchInterval: 30_000,
  });

  const runs = useQuery({
    queryKey: ["gateway-reconcile-runs", scope.depId],
    queryFn: () => driftApi.runs(scope.depId!, { pageSize: 50 }),
    enabled: Boolean(scope.depId) && tab === "runs",
  });

  useEffect(() => {
    setSelectedId(null);
  }, [scope.depId, tab]);

  const rows = reports.data?.items ?? [];

  useEffect(() => {
    if (rows.length === 0) {
      setSelectedId(null);
      return;
    }

    if (!selectedId || !rows.some((row) => row.id === selectedId)) {
      setSelectedId(rows[0].id);
    }
  }, [rows, selectedId]);

  const selected = rows.find((row) => row.id === selectedId) ?? null;

  const reconcile = useMutation({
    mutationFn: () => driftApi.reconcile(scope.depId!),
    onSuccess: () => {
      notify("success", t("gateway.drift.reconcileDone"));
      setConfirm(false);
      queryClient.invalidateQueries({ queryKey: ["gateway-drift"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-reconcile-runs"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
    },
    onError: (err) => {
      setConfirm(false);
      notify("error", errorMessage(err));
    },
  });

  const disposition = useMutation({
    mutationFn: ({ item, action }: { item: DriftItem; action: "accept" | "ignore" }) =>
      driftApi.createDisposition(scope.depId!, {
        kind: item.kind,
        resourceId: item.resourceId,
        itemType: item.type,
        observedHash: item.observedHash ?? item.expectedHash ?? "",
        action,
        note: null,
        expiresAt:
          action === "ignore"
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
      driftApi.fix(scope.depId!, {
        kind: item.kind,
        resourceId: item.resourceId,
        itemType: item.type,
        observedHash: item.observedHash ?? item.expectedHash ?? "",
        deleteOrphan,
      }),
    onSuccess: () => {
      notify("success", t("gateway.drift.fixDone"));
      setOrphanItem(null);
      queryClient.invalidateQueries({ queryKey: ["gateway-drift"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-reconcile-runs"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
    },
    onError: (err) => {
      setOrphanItem(null);
      notify("error", errorMessage(err));
    },
  });

  const open = rows.filter((row) => row.status === "open");  const missing = open.flatMap((row) => row.items).filter((item) => item.type === "missing").length;
  const modified = open.flatMap((row) => row.items).filter((item) => item.type === "modified").length;
  const orphan = open.flatMap((row) => row.items).filter((item) => item.type === "orphan").length;

  if (!scope.depId) {
    return (
      <div className="page">
        <PageHeader title={t("gateway.drift.title")} subtitle={t("gateway.drift.subtitle")} />
        <div className="page-body page-body--wide">
          <section className="list-card">
            <GatewayScopeEmpty />
          </section>
        </div>
      </div>
    );
  }

  return (
    <div className="page">
      <PageHeader title={t("gateway.drift.title")} subtitle={t("gateway.drift.subtitle")} />

      <SummaryStrip
        items={[
          { label: t("gateway.drift.status.open"), value: open.length },
          { label: t("gateway.drift.item.missing"), value: missing },
          { label: t("gateway.drift.item.modified"), value: modified },
          { label: t("gateway.drift.item.orphan"), value: orphan },
        ]}
      />

      <Tabs
        value={tab}
        onChange={setTab}
        ariaLabel={t("gateway.drift.title")}
        items={[
          { key: "reports", label: t("gateway.drift.tab.reports"), count: reports.data?.total },
          { key: "runs", label: t("gateway.drift.tab.runs"), count: runs.data?.total },
        ]}
      />

      {tab === "reports" ? (
        <div className="page-body">
          <section className="list-card" aria-label={t("gateway.drift.tab.reports")}>
            {reports.isLoading && rows.length === 0 ? (
              <div className="loading-block">
                <span className="spinner" aria-hidden="true" />
                {t("common.loading")}
              </div>
            ) : (
              <DriftTable rows={rows} selectedId={selectedId} onSelect={setSelectedId} />
            )}
          </section>

          {selected ? (
            <DriftLeaf
              key={selected.id}
              report={selected}
              canPublish={canPublish}
              reconciling={reconcile.isPending}
              onReconcile={() => setConfirm(true)}
              onFix={(item) => fix.mutate({ item })}
              onAccept={(item) => disposition.mutate({ item, action: "accept" })}
              onIgnore={(item) => disposition.mutate({ item, action: "ignore" })}
              onDeleteOrphan={setOrphanItem}
            />
          ) : (
            <aside className="leaf leaf-empty">
              <h2>{t("gateway.drift.noDrift")}</h2>
              <p>{t("gateway.drift.noDriftHint")}</p>
            </aside>
          )}
        </div>
      ) : (
        <div className="page-body page-body--wide">
          <section className="list-card" aria-label={t("gateway.drift.tab.runs")}>
            <ReconcileRunsTable rows={runs.data?.items ?? []} />
          </section>
        </div>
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
