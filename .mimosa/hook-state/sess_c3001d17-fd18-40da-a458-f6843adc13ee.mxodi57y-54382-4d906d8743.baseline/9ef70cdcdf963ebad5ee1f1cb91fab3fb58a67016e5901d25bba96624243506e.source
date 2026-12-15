import type { AppDeploymentDetail } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function DeploymentContainers({ detail }: { detail: AppDeploymentDetail }) {
  const { t } = useI18n();
  const containers = detail.lastCheck?.containers ?? [];

  if (containers.length === 0) {
    return <EmptyState title={t("apps.deployments.detail.containers")} description={t("apps.deployments.detail.noContainers")} />;
  }

  const columns: ResourceColumn<(typeof containers)[number]>[] = [
    {
      key: "name",
      label: t("apps.deployments.detail.containers"),
      rowHeader: true,
      cell: (row) => <span className="mono">{row.name}</span>,
    },
    {
      key: "state",
      label: t("apps.deployments.table.status"),
      cell: (row) => <StatusBadge tone={row.state === "running" ? "success" : "warning"}>{row.state}</StatusBadge>,
    },
    {
      key: "health",
      label: t("apps.deployments.table.health"),
      cell: (row) => row.health ?? "—",
    },
    {
      key: "image",
      label: t("apps.deployments.detail.package"),
      cell: (row) => <span className="mono apps-truncate" title={row.image}>{row.image}</span>,
    },
    {
      key: "id",
      label: "ID",
      cell: (row) => <span className="mono">{row.containerId.slice(0, 12)}</span>,
    },
  ];

  return (
    <ResourceTable
      caption={t("apps.deployments.detail.containers")}
      rows={containers}
      columns={columns}
      rowKey={(row) => row.containerId || row.name}
    />
  );
}
