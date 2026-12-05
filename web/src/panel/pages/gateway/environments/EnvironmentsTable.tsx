import { ChevronRight } from "lucide-react";
import type { GatewayEnvironment } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

export function EnvironmentsTable({ rows, onSelect }: {
  rows: GatewayEnvironment[];
  onSelect: (id: string) => void;
}) {
  const { t, lang } = useI18n();

  if (rows.length === 0) {
    return <EmptyState title={t("gateway.environments.empty")} description={t("gateway.environments.emptyHint")} />;
  }

  const columns: ResourceColumn<GatewayEnvironment>[] = [
    {
      key: "name",
      label: t("gateway.environments.table.name"),
      rowHeader: true,
      cell: (environment) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(environment.id)}>
            {environment.name}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small>{environment.description ?? "—"}</small>
        </div>
      ),
    },
    { key: "deployments", label: t("gateway.environments.table.deployments"), cell: (environment) => environment.deploymentCount },
    { key: "sort", label: t("gateway.environments.sortOrder"), cell: (environment) => environment.sortOrder },
    { key: "updated", label: t("gateway.environments.table.updated"), cell: (environment) => formatDateTime(environment.updatedAt, lang) },
  ];

  return <ResourceTable caption={t("gateway.environments.tabEnvironments")} rows={rows} columns={columns}
    rowKey={(environment) => environment.id} />;
}
