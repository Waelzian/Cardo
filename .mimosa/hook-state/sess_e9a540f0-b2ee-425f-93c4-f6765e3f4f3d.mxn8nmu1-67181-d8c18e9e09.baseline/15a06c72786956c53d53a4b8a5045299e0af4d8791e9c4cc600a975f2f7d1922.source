import { ChevronRight } from "lucide-react";
import type { GatewayRegistryEntry } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { GatewayStatusBadge } from "../shared/GatewayBadges";
import { useGatewayLabels } from "../shared/gatewayFormat";
import "./RegistryPage.css";

export function RegistryTable({ rows, onSelect }: {
  rows: GatewayRegistryEntry[];
  onSelect: (id: string) => void;
}) {
  const { t } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return <EmptyState title={t("gateway.registry.empty")} description={t("gateway.registry.emptyHint")} illustration="gateway" />;
  }

  const columns: ResourceColumn<GatewayRegistryEntry>[] = [
    {
      key: "name",
      label: t("gateway.registry.table.name"),
      rowHeader: true,
      cell: (entry) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(entry.id)}>
            {entry.name}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small>{entry.hostNodeName ? `${entry.hostNodeName} · ${entry.adminUrl}` : entry.adminUrl}</small>
        </div>
      ),
    },
    {
      key: "kind",
      label: t("gateway.registry.table.kind"),
      cell: (entry) => (
        <span className="registry-kind">{t(`gateway.registry.kind.${entry.kind}`)}</span>
      ),
    },
    {
      key: "health",
      label: t("gateway.registry.table.health"),
      cell: (entry) => {
        const health = labels.health(entry.healthStatus);
        return <GatewayStatusBadge status={health.status}>{health.label}</GatewayStatusBadge>;
      },
    },
    {
      key: "version",
      label: t("gateway.registry.table.version"),
      cell: (entry) => (
        <div className="workspace-record">
          <span className="mono">{entry.apisixVersion ?? "—"}</span>
          <small>{cardoAuthState(entry, t)}</small>
        </div>
      ),
    },
    {
      key: "release",
      label: t("gateway.registry.table.release"),
      cell: (entry) => {
        const state = releaseState(entry);
        return <StatusBadge tone={state.tone}>{t(state.key)}</StatusBadge>;
      },
    },
    {
      key: "drift",
      label: t("gateway.registry.table.drift"),
      cell: (entry) => (
        <div className="workspace-record">
          <StatusBadge tone={entry.hasOpenDrift ? "warning" : "neutral"}>
            {t(entry.hasOpenDrift ? "gateway.registry.drift.open" : "gateway.registry.drift.none")}
          </StatusBadge>
          {entry.kind === "external" ? (
            <small>{t("gateway.registry.drift.reportOnly")}</small>
          ) : null}
        </div>
      ),
    },
    {
      key: "agents",
      label: t("gateway.registry.table.agents"),
      cell: (entry) => entry.agentCount === 0
        ? "—"
        : <span className="mono">{entry.onlineAgentCount}/{entry.agentCount}</span>,
    },
  ];

  return <ResourceTable caption={t("gateway.registry.title")} rows={rows} columns={columns}
    rowKey={(entry) => entry.id} />;
}

function releaseState(entry: GatewayRegistryEntry): {
  tone: "neutral" | "success" | "warning";
  key: "gateway.registry.release.none" | "gateway.registry.release.converged" | "gateway.registry.release.pending";
} {
  if (!entry.targetReleaseId) {
    return { tone: "neutral", key: "gateway.registry.release.none" };
  }

  return entry.targetReleaseId === entry.appliedReleaseId
    ? { tone: "success", key: "gateway.registry.release.converged" }
    : { tone: "warning", key: "gateway.registry.release.pending" };
}

function cardoAuthState(
  entry: GatewayRegistryEntry,
  t: (key: MessageKey, vars?: Record<string, string | number>) => string,
) {
  if (entry.cardoAuthPresent === true) {
    return entry.cardoAuthVersion
      ? t("gateway.registry.cardoAuth.present", { version: entry.cardoAuthVersion })
      : t("gateway.registry.cardoAuth.presentNoVersion");
  }

  return t(entry.cardoAuthPresent === false
    ? "gateway.registry.cardoAuth.absent"
    : "gateway.registry.cardoAuth.unknown");
}
