import { ChevronRight } from "lucide-react";
import type { DriftReport } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { GatewayStatusBadge } from "../shared/GatewayBadges";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function DriftTable({ rows, onSelect }: {
  rows: DriftReport[];
  onSelect: (id: string) => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return <EmptyState title={t("gateway.drift.empty")} description={t("gateway.drift.emptyHint")} />;
  }

  const columns: ResourceColumn<DriftReport>[] = [
    {
      key: "summary",
      label: t("gateway.drift.table.summary"),
      rowHeader: true,
      cell: (report) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(report.id)}>
            {report.summary ?? report.id.slice(0, 8)}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small className="mono">{report.releaseId?.slice(0, 8) ?? "—"}</small>
        </div>
      ),
    },
    {
      key: "status",
      label: t("gateway.drift.table.status"),
      cell: (report) => {
        const status = labels.drift(report.status);
        return <GatewayStatusBadge status={status.status}>{status.label}</GatewayStatusBadge>;
      },
    },
    { key: "items", label: t("gateway.drift.table.items"), cell: (report) => report.items.length },
    { key: "detected", label: t("gateway.drift.table.detected"), cell: (report) => formatDateTime(report.detectedAt, lang) },
  ];

  return <ResourceTable caption={t("gateway.drift.tab.reports")} rows={rows} columns={columns}
    rowKey={(report) => report.id} />;
}
