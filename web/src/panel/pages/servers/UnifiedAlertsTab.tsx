import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { observabilityApi, serversApi } from "@/panel/api";
import type { AlertEvent, PlatformAlert } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState, StatusBadge, Tag } from "@/shared/components/ui/Feedback";
import { Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { severityLabel, severityTone } from "../gateway/observability/observabilityFormat";
import { comparatorSymbol, metricLabel, metricUnit } from "./alertFormat";

export function UnifiedAlertsTab() {
  const { t, lang } = useI18n();
  const [source, setSource] = useState<"all" | "platform" | "vmalert">("all");
  const [state, setState] = useState("");
  const [severity, setSeverity] = useState("");

  const platformAlerts = useQuery({
    queryKey: ["observability-alerts-unified", source, state, severity],
    queryFn: () =>
      observabilityApi.alerts({
        source,
        state: state || undefined,
        severity: severity || undefined,
        page: 1,
        pageSize: 50,
      }),
    placeholderData: keepPreviousData,
    refetchInterval: 15_000,
    refetchIntervalInBackground: false,
  });

  const nodeEvents = useQuery({
    queryKey: ["alert-events-unified", state],
    queryFn: () => serversApi.alertEvents(state || undefined, 50),
    placeholderData: keepPreviousData,
    refetchInterval: 15_000,
    refetchIntervalInBackground: false,
  });

  const platformCols: ResourceColumn<PlatformAlert>[] = [
    {
      key: "state",
      label: t("alert.state"),
      rowHeader: true,
      cell: (row) => (
        <StatusBadge tone={row.state === "firing" ? "warning" : "success"}>
          {t(row.state === "firing" ? "alert.firing" : "alert.resolved")}
        </StatusBadge>
      ),
    },
    {
      key: "source",
      label: t("obs.alerts.source"),
      cell: (row) => (
        <Tag tone={row.kind.startsWith("vmalert:") ? "info" : "neutral"}>
          {row.kind.startsWith("vmalert:") ? t("obs.alerts.sourceVmAlert") : t("obs.alerts.sourcePlatform")}
        </Tag>
      ),
    },
    {
      key: "severity",
      label: t("obs.table.alerts"),
      cell: (row) => <StatusBadge tone={severityTone(row.severity)}>{severityLabel(t, row.severity)}</StatusBadge>,
    },
    { key: "summary", label: t("alert.rule"), cell: (row) => row.summary },
    { key: "subject", label: t("obs.alerts.subject"), cell: (row) => row.subjectName ?? row.subjectId },
    { key: "started", label: t("alert.startedAt"), cell: (row) => formatDateTime(row.startedAt, lang) },
    { key: "resolved", label: t("alert.resolvedAt"), cell: (row) => (row.resolvedAt ? formatDateTime(row.resolvedAt, lang) : "—") },
  ];

  const nodeCols: ResourceColumn<AlertEvent>[] = [
    {
      key: "state",
      label: t("alert.state"),
      rowHeader: true,
      cell: (row) => (
        <StatusBadge tone={row.state === "firing" ? "warning" : "success"}>
          {t(row.state === "firing" ? "alert.firing" : "alert.resolved")}
        </StatusBadge>
      ),
    },
    { key: "rule", label: t("alert.rule"), cell: (row) => row.ruleName },
    { key: "server", label: t("servers.table.name"), cell: (row) => row.serverName },
    { key: "metric", label: t("alert.metric"), cell: (row) => (metricLabel(row.metric) ? t(metricLabel(row.metric)!) : row.metric) },
    { key: "value", label: t("alert.value"), cell: (row) => `${row.observedValue} ${metricUnit(row.metric)} ${comparatorSymbol(row.comparator)} ${row.threshold}` },
    { key: "started", label: t("alert.startedAt"), cell: (row) => formatDateTime(row.startedAt, lang) },
    { key: "resolved", label: t("alert.resolvedAt"), cell: (row) => (row.resolvedAt ? formatDateTime(row.resolvedAt, lang) : "—") },
  ];

  return (
    <div className="f-stack">
      <WorkspaceSection
        title={t("alert.unified.title")}
        actions={
          <div className="workspace-inline-actions">
            <Select value={source} aria-label={t("obs.alerts.source")} onChange={(e) => setSource(e.target.value as "all" | "platform" | "vmalert")}>
              <option value="all">{t("obs.alerts.sourceAll")}</option>
              <option value="platform">{t("obs.alerts.sourcePlatform")}</option>
              <option value="vmalert">{t("obs.alerts.sourceVmAlert")}</option>
            </Select>
            <Select value={state} aria-label={t("alert.state")} onChange={(e) => setState(e.target.value)}>
              <option value="">{t("alert.stateAll")}</option>
              <option value="firing">{t("alert.firing")}</option>
              <option value="resolved">{t("alert.resolved")}</option>
            </Select>
            <Select value={severity} aria-label={t("obs.table.alerts")} onChange={(e) => setSeverity(e.target.value)}>
              <option value="">{t("alert.stateAll")}</option>
              <option value="critical">{t("obs.alerts.severity.critical")}</option>
              <option value="warning">{t("obs.alerts.severity.warning")}</option>
              <option value="info">{t("obs.alerts.severity.info")}</option>
            </Select>
          </div>
        }
      >
        {(platformAlerts.data?.items ?? []).length === 0 ? (
          <EmptyState plain title={t("alert.unified.empty")} />
        ) : (
          <ResourceTable caption={t("alert.unified.title")} rows={platformAlerts.data?.items ?? []} columns={platformCols} rowKey={(row) => row.id} />
        )}
      </WorkspaceSection>

      {source === "all" ? (
        <WorkspaceSection title={t("alert.unified.nodeTitle")}>
          {(nodeEvents.data?.items ?? []).length === 0 ? (
            <EmptyState plain title={t("alert.noEvents")} />
          ) : (
            <ResourceTable caption={t("alert.unified.nodeTitle")} rows={nodeEvents.data?.items ?? []} columns={nodeCols} rowKey={(row) => row.id} />
          )}
        </WorkspaceSection>
      ) : null}
    </div>
  );
}
