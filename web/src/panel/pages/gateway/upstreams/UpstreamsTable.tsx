import { ChevronRight } from "lucide-react";
import type { UpstreamCluster } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function UpstreamsTable({ rows, onSelect }: {
  rows: UpstreamCluster[];
  onSelect: (id: string) => void;
}) {
  const { t } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return <EmptyState title={t("gateway.upstreams.empty")} description={t("gateway.upstreams.emptyHint")} />;
  }

  const columns: ResourceColumn<UpstreamCluster>[] = [
    {
      key: "name",
      label: t("gateway.upstreams.table.name"),
      rowHeader: true,
      cell: (cluster) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(cluster.id)}>
            {cluster.name}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small className="mono">{cluster.scheme} · {labels.lbType(cluster.lbType)}</small>
        </div>
      ),
    },
    { key: "passHost", label: t("gateway.upstreams.table.passHost"), cell: (cluster) => labels.passHost(cluster.passHost) },
    {
      key: "destinations",
      label: t("gateway.upstreams.table.destinations"),
      cell: (cluster) => {
        const active = cluster.destinations.filter((item) => item.enabled).length;
        return active === 0
          ? <StatusBadge tone="warning">0 / {cluster.destinations.length}</StatusBadge>
          : <span>{active} / {cluster.destinations.length}</span>;
      },
    },
    { key: "routes", label: t("gateway.upstreams.table.routes"), cell: (cluster) => cluster.routeCount },
  ];

  return <ResourceTable caption={t("gateway.upstreams.title")} rows={rows} columns={columns}
    rowKey={(cluster) => cluster.id} />;
}
