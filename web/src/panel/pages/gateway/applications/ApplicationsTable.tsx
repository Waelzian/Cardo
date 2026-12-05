import { ChevronRight, Plus } from "lucide-react";
import type { GatewayApplication } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

export function ApplicationsTable({ rows, loading, error, onRetry, onSelect, onCreate }: {
  rows: GatewayApplication[];
  loading: boolean;
  error: boolean;
  onRetry: () => void;
  onSelect: (id: string) => void;
  onCreate?: () => void;
}) {
  const { t, lang } = useI18n();

  if (error) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("gateway.applications.loadError")}</h2>
        <p>{t("common.loadFailed")}</p>
        <Button size="small" onClick={onRetry}>{t("common.retry")}</Button>
      </div>
    );
  }

  if (loading && rows.length === 0) {
    return <TableSkeleton label={t("common.loading")} columns={5} rows={5} />;
  }

  if (rows.length === 0) {
    return (
      <EmptyState
        title={t("gateway.applications.empty")}
        description={t("gateway.applications.emptyHint")}
        action={onCreate ? <Button size="small" variant="secondary" onClick={onCreate}>
          <Plus size={16} aria-hidden="true" />{t("gateway.applications.new")}
        </Button> : null}
      />
    );
  }

  const columns: ResourceColumn<GatewayApplication>[] = [
    {
      key: "name",
      label: t("gateway.applications.table.name"),
      rowHeader: true,
      cell: (application) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(application.id)}>
            {application.name}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small>{application.description ?? application.id.slice(0, 8)}</small>
        </div>
      ),
    },
    {
      key: "resource",
      label: t("gateway.applications.table.resource"),
      cell: (application) => application.resourceDisplayName ?? application.resourceIdentifier
        ?? <span className="f-muted">—</span>,
    },
    { key: "routes", label: t("gateway.applications.table.routes"), cell: (application) => application.routeCount },
    {
      key: "status",
      label: t("gateway.applications.table.status"),
      cell: (application) => <StatusBadge tone={application.enabled ? "success" : "neutral"}>
        {application.enabled ? t("common.enabled") : t("common.disabled")}
      </StatusBadge>,
    },
    {
      key: "updated",
      label: t("gateway.applications.table.updated"),
      cell: (application) => formatDateTime(application.updatedAt, lang),
    },
  ];

  return <ResourceTable caption={t("gateway.applications.title")} rows={rows} columns={columns}
    rowKey={(application) => application.id} />;
}
