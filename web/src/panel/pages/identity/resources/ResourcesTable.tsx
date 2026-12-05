import { ChevronRight, Plus } from "lucide-react";
import type { ResourceSummary } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function ResourcesTable({ rows, loading, error, onRetry, onSelect, onCreate }: {
  rows: ResourceSummary[];
  loading: boolean;
  error: boolean;
  onRetry: () => void;
  onSelect: (id: string) => void;
  onCreate?: () => void;
}) {
  const { t } = useI18n();

  if (error) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("resources.loadError")}</h2>
        <p>{t("common.loadFailed")}</p>
        <Button size="small" onClick={onRetry}>{t("common.retry")}</Button>
      </div>
    );
  }

  if (loading) {
    return <TableSkeleton label={t("common.loading")} columns={4} rows={4} />;
  }

  if (rows.length === 0) {
    return (
      <EmptyState
        title={t("resources.empty")}
        action={onCreate ? <Button size="small" variant="secondary" onClick={onCreate}>
          <Plus size={16} aria-hidden="true" />{t("resources.create")}
        </Button> : null}
      />
    );
  }

  const columns: ResourceColumn<ResourceSummary>[] = [
    {
      key: "identifier",
      label: t("resources.identifier"),
      rowHeader: true,
      cell: (resource) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(resource.id)}>
            {resource.displayName}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small className="mono">{resource.identifier}</small>
        </div>
      ),
    },
    {
      key: "status",
      label: t("common.status"),
      cell: (resource) => <StatusBadge tone={resource.enabled ? "success" : "neutral"}>
        {resource.enabled ? t("common.enabled") : t("common.disabled")}
      </StatusBadge>,
    },
    { key: "scopes", label: t("resources.scopeCount"), cell: (resource) => resource.scopeCount },
    { key: "clients", label: t("resources.clientCount"), cell: (resource) => resource.clientCount },
  ];

  return <ResourceTable caption={t("resources.title")} rows={rows} columns={columns}
    rowKey={(resource) => resource.id} />;
}
