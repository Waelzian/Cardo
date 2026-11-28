import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import {
  errorMessage,
  gatewayAgentsApi,
  pluginInstallationsApi,
  pluginPacksApi,
} from "@/api";
import type { PluginInstallation } from "@/api/types";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";
import { formatDateTime } from "@/lib/format";
import { PluginInstallDialog } from "./PluginInstallDialog";

export function PluginInstallationsPanel({
  deploymentId,
  canWrite,
}: {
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
      query.state.data?.items.some((item) =>
        ["pending", "running", "rolling_back"].includes(item.status))
        ? 2000
        : false,
  });
  const agents = useQuery({
    queryKey: ["gateway-agents", deploymentId],
    queryFn: () => gatewayAgentsApi.list(deploymentId),
    refetchInterval: 15000,
  });
  const packs = useQuery({
    queryKey: ["gateway-plugin-packs"],
    queryFn: pluginPacksApi.list,
  });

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
    onError: (err) => notify("error", errorMessage(err)),
  });

  const remove = useMutation({
    mutationFn: (item: PluginInstallation) =>
      pluginInstallationsApi.uninstall(deploymentId, item.pluginName),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.operationRequested"));
      setUninstall(null);
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const items = installations.data?.items ?? [];
  const agentItems = agents.data?.items ?? [];

  return (
    <div>
      <div className="form-actions" style={{ marginBottom: 12 }}>
        <button
          type="button"
          className="btn btn-small"
          disabled={toggle.isPending || settings.isLoading}
          onClick={() => toggle.mutate(!(settings.data?.enabled ?? false))}
        >
          {settings.data?.enabled
            ? t("gateway.pluginPacks.disableInstallations")
            : t("gateway.pluginPacks.enableInstallations")}
        </button>
        <span className="hint">
          {t("gateway.pluginPacks.installationState", {
            count: settings.data?.installedCount ?? 0,
          })}
        </span>
        {canWrite && settings.data?.enabled ? (
          <button type="button" className="btn btn-primary btn-small" onClick={() => setInstallOpen(true)}>
            <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
            {t("gateway.pluginPacks.install")}
          </button>
        ) : null}
      </div>

      {!settings.data?.enabled ? (
        <div className="notice">{t("gateway.pluginPacks.installationsDisabledHint")}</div>
      ) : null}

      {installations.isLoading ? (
        <div className="loading-block"><span className="spinner" aria-hidden="true" />{t("common.loading")}</div>
      ) : items.length === 0 ? (
        <div className="table-empty">
          <h2>{t("gateway.pluginPacks.noInstallations")}</h2>
          <p>{t("gateway.pluginPacks.noInstallationsHint")}</p>
        </div>
      ) : (
        <div className="table-scroll">
          <table className="data-table">
            <thead>
              <tr>
                <th>{t("gateway.pluginPacks.plugin")}</th>
                <th>{t("gateway.pluginPacks.packageVersion")}</th>
                <th>{t("gateway.pluginPacks.operation")}</th>
                <th>{t("gateway.pluginPacks.installStatus")}</th>
                <th>{t("gateway.pluginPacks.agents")}</th>
                <th>{t("gateway.pluginPacks.requestedAt")}</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {items.map((item) => (
                <tr key={item.id}>
                  <td><b>{item.pluginName}</b></td>
                  <td className="tnum">{item.version ?? "—"}</td>
                  <td>{t(`gateway.pluginPacks.operation.${item.operation}` as MessageKey)}</td>
                  <td>
                    <div className="cell-primary">
                      <b>{t(`gateway.pluginPacks.installStatus.${item.status}` as MessageKey)}</b>
                      {item.error ? <span>{item.error}</span> : null}
                    </div>
                  </td>
                  <td>
                    {item.agents.map((agent) => (
                      <div key={agent.agentId} className="cell-primary">
                        <b>{agent.name}</b>
                        <span>{t(`gateway.pluginPacks.commandStatus.${agent.status}` as MessageKey)}</span>
                      </div>
                    ))}
                  </td>
                  <td className="tnum">{formatDateTime(item.requestedAt, lang)}</td>
                  <td className="cell-action">
                    {canWrite && item.status === "installed" ? (
                      <>
                        <button
                          type="button"
                          className="btn btn-small"
                          disabled={action.isPending}
                          onClick={() => action.mutate({ kind: "verify", id: item.id })}
                        >
                          {t("gateway.pluginPacks.verify")}
                        </button>
                        {item.previousVersionId ? (
                          <button
                            type="button"
                            className="btn btn-small btn-quiet"
                            disabled={action.isPending}
                            onClick={() => action.mutate({ kind: "rollback", id: item.id })}
                          >
                            {t("gateway.pluginPacks.rollback")}
                          </button>
                        ) : null}
                        <button
                          type="button"
                          className="btn btn-small btn-quiet"
                          onClick={() => setUninstall(item)}
                        >
                          {t("gateway.pluginPacks.uninstall")}
                        </button>
                      </>
                    ) : null}
                    {canWrite && item.status === "failed" ? (
                      <>
                        <button
                          type="button"
                          className="btn btn-small"
                          disabled={action.isPending}
                          onClick={() => action.mutate({ kind: "retry", id: item.id })}
                        >
                          {t("gateway.pluginPacks.retry")}
                        </button>
                        {item.previousVersionId ? (
                          <button
                            type="button"
                            className="btn btn-small btn-quiet"
                            disabled={action.isPending}
                            onClick={() => action.mutate({ kind: "rollback", id: item.id })}
                          >
                            {t("gateway.pluginPacks.rollback")}
                          </button>
                        ) : null}
                      </>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {installOpen ? (
        <PluginInstallDialog
          deploymentId={deploymentId}
          packs={(packs.data?.items ?? []).filter((pack) =>
            pack.versions.some((version) => version.status === "approved" && version.hasArchive))}
          agents={agentItems.filter((agent) => agent.online)}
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
