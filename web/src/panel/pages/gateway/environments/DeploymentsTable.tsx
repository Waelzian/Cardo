import { ChevronRight } from "lucide-react";
import type { DeploymentSummary } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { GatewayStatusBadge } from "../shared/GatewayBadges";
import { useGatewayLabels } from "../shared/gatewayFormat";
import "../registry/RegistryPage.css";

export function DeploymentsTable({ rows, onSelect }: {
  rows: DeploymentSummary[];
  onSelect: (id: string) => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return <EmptyState title={t("gateway.environments.deploymentEmpty")} description={t("gateway.noDeploymentHint")} />;
  }

  const columns: ResourceColumn<DeploymentSummary>[] = [
    {
      key: "name",
      label: t("gateway.environments.table.name"),
      rowHeader: true,
      cell: (deployment) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(deployment.id)}>
            {deployment.name}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small>{deployment.apisixVersion ? `APISIX ${deployment.apisixVersion}` : "—"}</small>
        </div>
      ),
    },
    {
      key: "kind",
      label: t("gateway.registry.table.kind"),
      cell: (deployment) => (
        <span className="registry-kind">{t(`gateway.registry.kind.${deployment.kind}`)}</span>
      ),
    },
    {
      key: "health",
      label: t("gateway.environments.table.health"),
      cell: (deployment) => {
        const health = labels.health(deployment.lastHealthStatus);
        return <GatewayStatusBadge status={health.status}>{health.label}</GatewayStatusBadge>;
      },
    },
    { key: "adminUrl", label: t("gateway.environments.table.adminUrl"), cell: (deployment) => <span className="mono">{deployment.adminUrl}</span> },
    { key: "apps", label: t("gateway.environments.table.apps"), cell: (deployment) => deployment.applicationCount },
    { key: "routes", label: t("gateway.environments.table.routes"), cell: (deployment) => deployment.routeCount },
    { key: "clusters", label: t("gateway.environments.table.clusters"), cell: (deployment) => deployment.clusterCount },
    { key: "updated", label: t("gateway.environments.table.updated"), cell: (deployment) => formatDateTime(deployment.updatedAt, lang) },
  ];

  return <ResourceTable caption={t("gateway.environments.tabDeployments")} rows={rows} columns={columns}
    rowKey={(deployment) => deployment.id} />;
}
