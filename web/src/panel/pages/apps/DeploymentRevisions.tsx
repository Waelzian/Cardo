import type { AppDeploymentDetail } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

export function DeploymentRevisions({ detail }: { detail: AppDeploymentDetail }) {
  const { t, lang } = useI18n();
  const versions = new Map<string, number>();
  detail.revisions.forEach((item) => versions.set(item.id, item.number));

  const columns: ResourceColumn<AppDeploymentDetail["revisions"][number]>[] = [
    {
      key: "number",
      label: t("apps.deployments.detail.target"),
      rowHeader: true,
      cell: (row) => <span className="mono">#{row.number}</span>,
    },
    {
      key: "version",
      label: t("apps.table.version"),
      cell: (row) => <span className="mono">{row.packageVersion}</span>,
    },
    {
      key: "reason",
      label: t("apps.deployments.detail.reason"),
      cell: (row) => t(`apps.operation.${row.reason}` as never),
    },
    {
      key: "source",
      label: t("apps.deployments.detail.sourceRevision"),
      cell: (row) => <span className="mono">{row.sourceRevisionId ? `#${versions.get(row.sourceRevisionId) ?? "?"}` : "—"}</span>,
    },
    {
      key: "created",
      label: t("apps.table.updated"),
      cell: (row) => <span className="mono">{formatDateTime(row.createdAt, lang)} · {row.createdByName ?? "—"}</span>,
    },
  ];

  if (detail.revisions.length === 0) {
    return <EmptyState title={t("apps.deployments.detail.revisions")} />;
  }

  return (
    <ResourceTable
      caption={t("apps.deployments.detail.revisions")}
      rows={detail.revisions}
      columns={columns}
      rowKey={(row) => row.id}
    />
  );
}
