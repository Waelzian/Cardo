import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { errorMessage, gatewayAgentsApi, pluginInstallationsApi, pluginPacksApi } from "@/panel/api";
import type { PluginInstallation } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { ActionWithReason } from "@/shared/components/ui/ActionWithReason";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { formatDateTime } from "@/shared/lib/format";
import { PluginInstallDialog } from "./PluginInstallDialog";

export function PluginInstallationsPanel({ deploymentId, canWrite }: {
  deploymentId: string;
  canWrite: boolean;
}) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [installOpen, setInstallOpen] = useState(false);
  const [uninstall, setUninstall] = useState<PluginInstallation | null>(null);

  const settings = useQuery({
    queryKey: ["gateway-plugin-installation-settings", deploymentId],
    queryFn: () => pluginInstallationsApi.settings(deploymentId),
  });
  const installations = useQuery({
    queryKey: ["gateway-plugin-installations", deploymentId],
    queryFn: () => pluginInstallationsApi.list(deploymentId),
    refetchInterval: (query) =>
      query.state.data?.items.some((item) => ["pending", "running", "rolling_back"].includes(item.status))
        ? 2000
        : false,
  });
  const agents = useQuery({
    queryKey: ["gateway-agents", deploymentId],
    queryFn: () => gatewayAgentsApi.list(deploymentId),
    refetchInterval: 15000,
  });
  const packs = useQuery({ queryKey: ["gateway-plugin-packs"], queryFn: pluginPacksApi.list });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-plugin-installations", deploymentId] });
    queryClient.invalidateQueries({ queryKey: ["gateway-plugin-installation-settings", deploymentId] });
    queryClient.invalidateQueries({ queryKey: ["gateway-plugin-catalog", deploymentId] });
  };

  const toggle = useMutation({
    mutationFn: (enabled: boolean) => pluginInstallationsApi.updateSettings(deploymentId, enabled),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.installationsSaved"));
      queryClient.invalidateQueries({ queryKey: ["gateway-plugin-installation-settings", deploymentId] });
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const action = useMutation({
    mutationFn: async ({ kind, id }: { kind: "rollback" | "verify" | "retry"; id: string }) => {
      if (kind === "rollback") return pluginInstallationsApi.rollback(id);
      if (kind === "verify") return pluginInstallationsApi.verify(id);
      return pluginInstallationsApi.retry(id);
    },
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.operationRequested"));
      invalidate();
    },
    onError: (err) => notify("error", err instanceof Error ? err.message : String(err)),
  });

  const remove = useMutation({
    mutationFn: (item: PluginInstallation) => pluginInstallationsApi.uninstall(deploymentId, item.pluginName),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.operationRequested"));
      setUninstall(null);
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const items = installations.data?.items ?? [];
  const agentItems = agents.data?.items ?? [];
  const onlineAgents = agentItems.filter((agent) => agent.online);
  const enabled = settings.data?.enabled ?? false;
  const installReason = !enabled
    ? `${t("gateway.capability.reason.plugin_installations_disabled")} · ${t("gateway.capability.remediation.plugin_installations_disabled")}`
    : onlineAgents.length === 0
      ? `${t(agentItems.length > 0
        ? "gateway.capability.reason.agent_offline"
        : "gateway.capability.reason.agent_not_enrolled")} · ${t(agentItems.length > 0
        ? "gateway.capability.remediation.agent_offline"
        : "gateway.capability.remediation.agent_not_enrolled")}`
      : null;

  const columns: ResourceColumn<PluginInstallation>[] = [
    {
      key: "plugin",
      label: t("gateway.pluginPacks.plugin"),
      rowHeader: true,
      cell: (item) => <b className="mono">{item.pluginName}</b>,
    },
    { key: "version", label: t("gateway.pluginPacks.packageVersion"), cell: (item) => item.version ?? "—" },
    { key: "operation", label: t("gateway.pluginPacks.operation"), cell: (item) => t(`gateway.pluginPacks.operation.${item.operation}` as MessageKey) },
    {
      key: "status",
      label: t("gateway.pluginPacks.installStatus"),
      cell: (item) => (
        <span>
          <StatusBadge tone={item.status === "installed" ? "success" : item.status === "failed" ? "danger" : "warning"}>
            {t(`gateway.pluginPacks.installStatus.${item.status}` as MessageKey)}
          </StatusBadge>
          {item.error ? <small className="f-muted">{item.error}</small> : null}
        </span>
      ),
    },
    {
      key: "agents",
      label: t("gateway.pluginPacks.agents"),
      cell: (item) => (
        <span>
          {item.agents.map((agent) => (
            <small key={agent.agentId}>
              {agent.instanceName ? `${agent.instanceName} · ` : ""}
              {agent.name} · {t(`gateway.pluginPacks.commandStatus.${agent.status}` as MessageKey)}
            </small>
          ))}
          {item.skipped.map((target) => (
            <small key={target.instanceId ?? target.name} className="f-muted">
              {target.name} · {t(`gateway.pluginPacks.skippedReason.${target.reasonCode}` as MessageKey)}
            </small>
          ))}
        </span>
      ),
    },
    { key: "requested", label: t("gateway.pluginPacks.requestedAt"), cell: (item) => formatDateTime(item.requestedAt, lang) },
    {
      key: "actions",
      label: "",
      cell: (item) => canWrite ? (
        <span className="workspace-inline-actions">
          {item.status === "installed" ? (
            <>
              <Button size="small" variant="quiet" disabled={action.isPending}
                onClick={() => action.mutate({ kind: "verify", id: item.id })}>
                {t("gateway.pluginPacks.verify")}
              </Button>
              {item.previousVersionId ? (
                <Button size="small" variant="quiet" disabled={action.isPending}
                  onClick={() => action.mutate({ kind: "rollback", id: item.id })}>
                  {t("gateway.pluginPacks.rollback")}
                </Button>
              ) : null}
              <Button size="small" variant="danger" onClick={() => setUninstall(item)}>
                {t("gateway.pluginPacks.uninstall")}
              </Button>
            </>
          ) : null}
          {item.status === "failed" ? (
            <>
              <Button size="small" variant="quiet" disabled={action.isPending}
                onClick={() => action.mutate({ kind: "retry", id: item.id })}>
                {t("gateway.pluginPacks.retry")}
              </Button>
              {item.previousVersionId ? (
                <Button size="small" variant="quiet" disabled={action.isPending}
                  onClick={() => action.mutate({ kind: "rollback", id: item.id })}>
                  {t("gateway.pluginPacks.rollback")}
                </Button>
              ) : null}
            </>
          ) : null}
        </span>
      ) : null,
    },
  ];

  return (
    <div>
      <div className="workspace-toolbar">
        <Button size="small" variant="secondary" busy={toggle.isPending} disabled={settings.isLoading}
          onClick={() => toggle.mutate(!enabled)}>
          {enabled
            ? t("gateway.pluginPacks.disableInstallations")
            : t("gateway.pluginPacks.enableInstallations")}
        </Button>
        <span className="f-muted">
          {t("gateway.pluginPacks.installationState", { count: settings.data?.installedCount ?? 0 })}
        </span>
        {canWrite ? (
          <ActionWithReason reason={installReason}>
            <Button
              size="small"
              variant="primary"
              onClick={() => setInstallOpen(true)}
            >
              <Plus size={16} aria-hidden="true" />{t("gateway.pluginPacks.install")}
            </Button>
          </ActionWithReason>
        ) : null}
      </div>

      {!enabled ? <p className="f-notice">{t("gateway.pluginPacks.installationsDisabledHint")}</p> : null}
      {enabled && onlineAgents.length === 0 ? (
        <p className="f-notice">{t("gateway.pluginPacks.agentNotEnrolledHint")}</p>
      ) : null}

      {installations.isLoading ? (
        <TableSkeleton label={t("common.loading")} columns={5} rows={4} />
      ) : items.length === 0 ? (
        <EmptyState title={t("gateway.pluginPacks.noInstallations")} description={t("gateway.pluginPacks.noInstallationsHint")} />
      ) : (
        <ResourceTable caption={t("gateway.pluginPacks.tabInstallations")} rows={items}
          columns={columns} rowKey={(item) => item.id} />
      )}

      {installOpen ? (
        <PluginInstallDialog
          deploymentId={deploymentId}
          packs={(packs.data?.items ?? []).filter((pack) =>
            pack.versions.some((version) => version.status === "approved" && version.hasArchive))}
          agents={onlineAgents}
          onClose={() => setInstallOpen(false)}
          onInstalled={() => {
            setInstallOpen(false);
            invalidate();
          }}
        />
      ) : null}

      {uninstall ? (
        <ConfirmDialog
          title={t("gateway.pluginPacks.uninstallTitle")}
          message={uninstall.pluginName}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(uninstall)}
          onClose={() => setUninstall(null)}
        />
      ) : null}
    </div>
  );
}
