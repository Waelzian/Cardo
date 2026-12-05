import type { GatewayObservabilityItem } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  formatPercent,
  formatRate,
  healthKey,
  healthTone,
} from "./observabilityFormat";
import "./ObservabilityPage.css";

export function GatewayMetricsTable({ items, selectedId, onSelect }: {
  items: GatewayObservabilityItem[];
  selectedId: string | null;
  onSelect: (id: string) => void;
}) {
  const { t } = useI18n();

  if (items.length === 0) {
    return <EmptyState title={t("obs.error.title")} description={t("obs.series.select")} />;
  }

  const columns: ResourceColumn<GatewayObservabilityItem>[] = [
    {
      key: "gateway",
      label: t("obs.table.gateway"),
      rowHeader: true,
      cell: (item) => (
        <div className="workspace-record">
          <button
            type="button"
            className="workspace-record-link"
            aria-current={selectedId === item.deploymentId ? "true" : undefined}
            onClick={() => onSelect(item.deploymentId)}
          >
            {item.name}
          </button>
          <small>
            {item.environmentName} · {item.kind === "managed"
              ? t("obs.kind.managed")
              : t("obs.kind.external")}
          </small>
        </div>
      ),
    },
    {
      key: "health",
      label: t("obs.table.health"),
      cell: (item) => (
        <StatusBadge tone={healthTone(item.healthStatus)}>
          {t(healthKey(item.healthStatus))}
        </StatusBadge>
      ),
    },
    {
      key: "metrics",
      label: t("obs.table.metrics"),
      cell: (item) => (
        <StatusBadge tone={item.metricsRead ? "success" : "neutral"}>
          {t(item.metricsRead ? "obs.capability.read" : "obs.capability.unavailable")}
        </StatusBadge>
      ),
    },
    {
      key: "logs",
      label: t("obs.table.logs"),
      cell: (item) => (
        <StatusBadge tone={item.logRead ? "success" : "neutral"}>
          {t(item.logRead ? "obs.capability.read" : "obs.capability.unavailable")}
        </StatusBadge>
      ),
    },
    {
      key: "requests",
      label: t("obs.table.requests"),
      cell: (item) => (
        <div className="workspace-record">
          <span className="mono">{formatRate(item.requests)}</span>
          <small>{t("obs.table.denied")} {formatRate(item.denied)}</small>
        </div>
      ),
    },
    {
      key: "denyRate",
      label: t("obs.table.denyRate"),
      cell: (item) => (
        <span className={item.denyRate >= 0.5 ? "obs-danger" : undefined}>
          {formatPercent(item.denyRate)}
        </span>
      ),
    },
    {
      key: "redis",
      label: t("obs.table.redis"),
      cell: (item) => (
        <span className={item.redisUnavailable > 0 ? "obs-danger" : undefined}>
          {formatRate(item.redisUnavailable)}
        </span>
      ),
    },
    {
      key: "idp",
      label: t("obs.table.idp"),
      cell: (item) => (
        <span className={item.idpUnavailable > 0 ? "obs-danger" : undefined}>
          {formatRate(item.idpUnavailable)}
        </span>
      ),
    },
    {
      key: "refresh",
      label: t("obs.table.refresh"),
      cell: (item) => (
        <span className={item.refreshFail > 0 ? "obs-warning" : undefined}>
          {formatRate(item.refreshFail)}
        </span>
      ),
    },
    {
      key: "alerts",
      label: t("obs.table.alerts"),
      cell: (item) => item.openAlerts > 0
        ? <StatusBadge tone="warning">{item.openAlerts}</StatusBadge>
        : <span className="obs-muted">—</span>,
    },
  ];

  return (
    <ResourceTable
      caption={t("obs.title")}
      rows={items}
      columns={columns}
      rowKey={(item) => item.deploymentId}
    />
  );
}
