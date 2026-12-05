import { ChevronRight } from "lucide-react";
import type { AppPackageSummary } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import "./AppStoreWorkspace.css";

export function AppStoreTable({ rows, onOpen }: {
  rows: AppPackageSummary[];
  onOpen: (id: string) => void;
}) {
  const { t, lang } = useI18n();

  if (rows.length === 0) {
    return <EmptyState title={t("apps.empty")} description={t("apps.emptyHint")} />;
  }

  const columns: ResourceColumn<AppPackageSummary>[] = [
    {
      key: "name",
      label: t("apps.table.name"),
      rowHeader: true,
      cell: (row) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onOpen(row.id)}>
            {row.name}
            <ChevronRight size={16} aria-hidden="true" />
          </button>
          <small>{row.slug}{row.description ? ` · ${row.description}` : ""}</small>
        </div>
      ),
    },
    {
      key: "version",
      label: t("apps.table.version"),
      cell: (row) => <span className="mono">{row.currentVersion ?? "—"}</span>,
    },
    {
      key: "source",
      label: t("apps.table.source"),
      cell: (row) => <span className="registry-kind">{t(row.source === "builtin" ? "apps.source.builtin" : "apps.source.uploaded")}</span>,
    },
    {
      key: "system",
      label: t("apps.table.system"),
      cell: (row) => (
        <span className="registry-kind">
          {t(row.system ? "apps.kind.system" : "apps.kind.regular")}
        </span>
      ),
    },
    {
      key: "deployments",
      label: t("apps.table.deployments"),
      cell: (row) => <span className="mono">{row.deploymentCount}</span>,
    },
    {
      key: "updated",
      label: t("apps.table.updated"),
      cell: (row) => <span className="mono">{formatDateTime(row.updatedAt, lang)}</span>,
    },
  ];

  return (
    <ResourceTable
      caption={t("apps.title")}
      rows={rows}
      columns={columns}
      rowKey={(row) => row.id}
    />
  );
}
