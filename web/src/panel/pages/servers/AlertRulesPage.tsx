import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, serversApi } from "@/panel/api";
import type { AlertEvent, AlertRule } from "@/shared/api/types";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { Select } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { AlertRuleDialog } from "./AlertRuleDialog";
import { UnifiedAlertsTab } from "./UnifiedAlertsTab";
import { comparatorSymbol, metricLabel, metricUnit } from "./alertFormat";
import "../identity/shared/IdentityWorkspace.css";
import "./ServersWorkspace.css";

export function AlertRulesPage() {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "servers.write");
  const [tab, setTab] = useState<"events" | "rules">("events");
  const [form, setForm] = useState<{ rule: AlertRule | null } | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<AlertRule | null>(null);
  const [state, setState] = useState("");
  const [eventCursor, setEventCursor] = useState<string | undefined>(undefined);

  const rules = useQuery({ queryKey: ["alert-rules"], queryFn: serversApi.alertRules });
  const serverList = useQuery({ queryKey: ["servers-list"], queryFn: () => serversApi.listAll() });
  const events = useQuery({
    queryKey: ["alert-events", state, eventCursor ?? "first"],
    queryFn: () => serversApi.alertEvents(state || undefined, 100, eventCursor),
    placeholderData: keepPreviousData,
    refetchInterval: 15_000,
    refetchIntervalInBackground: false,
  });

  const remove = useMutation({
    mutationFn: (id: string) => serversApi.deleteAlertRule(id),
    onSuccess: () => {
      notify("success", t("alert.deleted"));
      setDeleteTarget(null);
      queryClient.invalidateQueries({ queryKey: ["alert-rules"] });
      queryClient.invalidateQueries({ queryKey: ["alert-events"] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const servers = serverList.data ?? [];
  const rulesRows = rules.data ?? [];
  const eventRows = events.data?.items ?? [];

  if (!rules.data && rules.isLoading) {
    return (
      <div className="workspace-page servers-workspace">
        <TableSkeleton label={t("common.loading")} columns={6} />
      </div>
    );
  }

  const ruleColumns: ResourceColumn<AlertRule>[] = [
    { key: "name", label: t("alert.name"), rowHeader: true, cell: (row) => row.name },
    { key: "metric", label: t("alert.metric"),
      cell: (row) => metricLabel(row.metric) ? t(metricLabel(row.metric)!) : row.metric },
    { key: "condition", label: t("alert.condition"),
      cell: (row) => `${comparatorSymbol(row.comparator)} ${row.threshold} ${metricUnit(row.metric)} · ${t("alert.durationValue", { minutes: Math.round(row.durationSeconds / 60) })}` },
    { key: "scope", label: t("alert.scope"), cell: (row) => describeScope(row, servers, t) },
    { key: "channels", label: t("alert.channels"), cell: (row) => channels(row, t) },
    { key: "status", label: t("alert.enabled"),
      cell: (row) => <StatusBadge tone={row.enabled ? "success" : "neutral"}>{t(enabledKey(row.enabled))}</StatusBadge> },
    { key: "actions", label: t("servers.actions"),
      cell: (row) => (
        <div className="workspace-inline-actions">
          {canWrite ? (
            <>
              <Button size="small" variant="quiet" onClick={() => setForm({ rule: row })}>{t("common.edit")}</Button>
              <Button size="small" variant="danger" onClick={() => setDeleteTarget(row)}>{t("common.delete")}</Button>
            </>
          ) : "—"}
        </div>
      ) },
  ];

  const eventColumns: ResourceColumn<AlertEvent>[] = [
    { key: "state", label: t("alert.state"), rowHeader: true,
      cell: (row) => <StatusBadge tone={row.state === "firing" ? "warning" : "success"}>{t(stateKey(row.state))}</StatusBadge> },
    { key: "rule", label: t("alert.rule"), cell: (row) => row.ruleName },
    { key: "server", label: t("servers.table.name"), cell: (row) => row.serverName },
    { key: "metric", label: t("alert.metric"), cell: (row) => metricLabel(row.metric) ? t(metricLabel(row.metric)!) : row.metric },
    { key: "value", label: t("alert.value"),
      cell: (row) => `${row.observedValue} ${metricUnit(row.metric)} ${comparatorSymbol(row.comparator)} ${row.threshold}` },
    { key: "started", label: t("alert.startedAt"), cell: (row) => formatDateTime(row.startedAt, lang) },
    { key: "resolved", label: t("alert.resolvedAt"),
      cell: (row) => row.resolvedAt ? formatDateTime(row.resolvedAt, lang) : "—" },
    { key: "notify", label: t("alert.notifyError"), cell: (row) => row.notifyError ?? "—" },
  ];

  return (
    <div className="workspace-page servers-workspace">
      <WorkspaceHeading
        title={t("alert.title")}
        description={t("alert.subtitle")}
        actions={
          canWrite && tab === "rules" ? (
            <Button variant="primary" onClick={() => setForm({ rule: null })}>{t("alert.create")}</Button>
          ) : null
        }
      />

      <FocusTabs
        items={[
          { key: "events" as const, label: t("alert.tab.events") },
          { key: "rules" as const, label: t("alert.tab.rules") },
        ]}
        value={tab}
        onChange={setTab}
        ariaLabel={t("alert.title")}
      />

      {tab === "events" ? (
        <UnifiedAlertsTab />
      ) : (
        <>
          <WorkspaceSection title={t("alert.rules")}>
            {rulesRows.length === 0 ? (
              <EmptyState plain title={t("alert.empty")} description={t("alert.emptyHint")} />
            ) : (
              <ResourceTable caption={t("alert.rules")} rows={rulesRows} columns={ruleColumns} rowKey={(row) => row.id} />
            )}
          </WorkspaceSection>

          <WorkspaceSection
            title={t("alert.events")}
            actions={
              <div className="workspace-inline-actions">
                <Select
                  value={state}
                  aria-label={t("alert.state")}
                  onChange={(event) => {
                    setState(event.target.value);
                    setEventCursor(undefined);
                  }}
                >
                  <option value="">{t("alert.stateAll")}</option>
                  <option value="firing">{t("alert.firing")}</option>
                  <option value="resolved">{t("alert.resolved")}</option>
                </Select>
                {eventCursor ? (
                  <Button size="small" variant="quiet" onClick={() => setEventCursor(undefined)}>
                    {t("alert.latestEvents")}
                  </Button>
                ) : null}
                {events.data?.nextCursor ? (
                  <Button size="small" variant="quiet" onClick={() => setEventCursor(events.data?.nextCursor ?? undefined)}>
                    {t("alert.moreEvents")}
                  </Button>
                ) : null}
              </div>
            }
          >
            {eventRows.length === 0 ? (
              <EmptyState plain title={t("alert.noEvents")} />
            ) : (
              <ResourceTable caption={t("alert.events")} rows={eventRows} columns={eventColumns} rowKey={(row) => row.id} />
            )}
          </WorkspaceSection>
        </>
      )}

      {form ? (
        <AlertRuleDialog
          rule={form.rule}
          servers={servers}
          onClose={() => setForm(null)}
          onSaved={() => {
            setForm(null);
            queryClient.invalidateQueries({ queryKey: ["alert-rules"] });
            queryClient.invalidateQueries({ queryKey: ["alert-events"] });
          }}
        />
      ) : null}

      {deleteTarget ? (
        <ConfirmDialog
          title={t("alert.deleteTitle")}
          message={deleteTarget.name}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(deleteTarget.id)}
          onClose={() => setDeleteTarget(null)}
        />
      ) : null}
    </div>
  );
}

function enabledKey(value: boolean): "alert.on" | "alert.off" {
  return value ? "alert.on" : "alert.off";
}

function stateKey(value: string): "alert.firing" | "alert.resolved" {
  return value === "firing" ? "alert.firing" : "alert.resolved";
}

function describeScope(row: AlertRule, servers: { id: string; name: string }[], t: ReturnType<typeof useI18n>["t"]): string {
  if (row.scopeMode === "all") {
    return t("alert.scope.all");
  }

  if (row.scopeMode === "tag") {
    return t("alert.scope.tagValue", { tag: row.scopeValue ?? "" });
  }

  return servers.find((server) => server.id === row.scopeValue)?.name ?? t("alert.scope.server");
}

function channels(row: AlertRule, t: ReturnType<typeof useI18n>["t"]): string {
  const list: string[] = [];
  if (row.emailEnabled) {
    list.push(t("alert.channelEmail"));
  }

  if (row.webhookEnabled) {
    list.push(t("alert.channelWebhook"));
  }

  return list.length === 0 ? "—" : list.join(" · ");
}
