import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { KeyRound } from "lucide-react";
import { useState } from "react";
import { errorMessage, gatewayAgentsApi } from "@/api";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { AgentEnrollmentDialog } from "./AgentEnrollmentDialog";

export function PluginAgentsPanel({
  deploymentId,
  canWrite,
}: {
  deploymentId: string;
  canWrite: boolean;
}) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [enrollOpen, setEnrollOpen] = useState(false);
  const [revoke, setRevoke] = useState<{ id: string; name: string } | null>(null);

  const agents = useQuery({
    queryKey: ["gateway-agents", deploymentId],
    queryFn: () => gatewayAgentsApi.list(deploymentId),
    refetchInterval: 15000,
  });

  const revokeAgent = useMutation({
    mutationFn: (id: string) => gatewayAgentsApi.revoke(id),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.agentRevoked"));
      setRevoke(null);
      queryClient.invalidateQueries({ queryKey: ["gateway-agents", deploymentId] });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const items = agents.data?.items ?? [];

  return (
    <div>
      <div className="form-actions" style={{ marginBottom: 12 }}>
        {canWrite ? (
          <button type="button" className="btn btn-primary btn-small" onClick={() => setEnrollOpen(true)}>
            <KeyRound size={14} strokeWidth={1.5} aria-hidden="true" />
            {t("gateway.pluginPacks.enrollAgent")}
          </button>
        ) : null}
        <a className="btn btn-small" href="/api/gateway/agents/ca">
          {t("gateway.pluginPacks.downloadCa")}
        </a>
        <span className="hint">{t("gateway.pluginPacks.agentsHint")}</span>
      </div>

      {agents.isLoading ? (
        <div className="loading-block"><span className="spinner" aria-hidden="true" />{t("common.loading")}</div>
      ) : items.length === 0 ? (
        <div className="table-empty">
          <h2>{t("gateway.pluginPacks.noAgents")}</h2>
          <p>{t("gateway.pluginPacks.noAgentsHint")}</p>
        </div>
      ) : (
        <div className="table-scroll">
          <table className="data-table">
            <thead>
              <tr>
                <th>{t("gateway.pluginPacks.agentName")}</th>
                <th>{t("gateway.pluginPacks.agentStatus")}</th>
                <th>{t("gateway.pluginPacks.agentVersion")}</th>
                <th>{t("gateway.pluginPacks.agentLastSeen")}</th>
                <th>{t("gateway.pluginPacks.agentCertificate")}</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {items.map((agent) => (
                <tr key={agent.id}>
                  <td>
                    <div className="cell-primary">
                      <b>{agent.name}</b>
                      <span>{agent.os ?? "—"} / {agent.arch ?? "—"}</span>
                    </div>
                  </td>
                  <td>
                    {agent.status === "revoked"
                      ? t("gateway.pluginPacks.agent.revoked")
                      : agent.online
                        ? t("gateway.pluginPacks.agent.online")
                        : t("gateway.pluginPacks.agent.offline")}
                  </td>
                  <td className="tnum">{agent.agentVersion ?? "—"}</td>
                  <td className="tnum">{formatDateTime(agent.lastSeenAt, lang)}</td>
                  <td className="tnum">
                    {agent.certificateExpiresAt
                      ? formatDateTime(agent.certificateExpiresAt, lang)
                      : "—"}
                  </td>
                  <td className="cell-action">
                    {canWrite && agent.status === "active" ? (
                      <button
                        type="button"
                        className="btn btn-small btn-quiet"
                        onClick={() => setRevoke({ id: agent.id, name: agent.name })}
                      >
                        {t("gateway.pluginPacks.revokeAgent")}
                      </button>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {enrollOpen ? (
        <AgentEnrollmentDialog
          deploymentId={deploymentId}
          onClose={() => setEnrollOpen(false)}
          onCreated={() => {
            queryClient.invalidateQueries({ queryKey: ["gateway-agents", deploymentId] });
          }}
        />
      ) : null}

      {revoke ? (
        <ConfirmDialog
          title={t("gateway.pluginPacks.revokeAgentTitle")}
          message={revoke.name}
          busy={revokeAgent.isPending}
          onConfirm={() => revokeAgent.mutate(revoke.id)}
          onClose={() => setRevoke(null)}
        />
      ) : null}
    </div>
  );
}
