import type { ReconcileRun } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { GatewayStatusBadge } from "../shared/GatewayBadges";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function ReconcileRunsTable({ rows }: { rows: ReconcileRun[] }) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return <EmptyState title={t("gateway.drift.runs.empty")} description={t("gateway.drift.reconcileConfirm")} />;
  }

  const columns: ResourceColumn<ReconcileRun>[] = [
    {
      key: "status",
      label: t("gateway.drift.table.status"),
      rowHeader: true,
      cell: (run) => {
        const status = labels.run(run.status);
        return <GatewayStatusBadge status={status.status}>{status.label}</GatewayStatusBadge>;
      },
    },
    { key: "steps", label: t("gateway.drift.runs.steps"), cell: (run) => run.steps.length },
    { key: "started", label: t("gateway.drift.runs.started"), cell: (run) => formatDateTime(run.startedAt, lang) },
    { key: "completed", label: t("gateway.releases.detail.completed"), cell: (run) => formatDateTime(run.completedAt, lang) },
    { key: "error", label: t("gateway.drift.runs.error"), cell: (run) => run.errorSummary ?? <span className="f-muted">—</span> },
  ];

  return <ResourceTable caption={t("gateway.drift.tab.runs")} rows={rows} columns={columns}
    rowKey={(run) => run.id} />;
}
