import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { KeyRound } from "lucide-react";
import { useState } from "react";
import { errorMessage, gatewayAgentsApi } from "@/panel/api";
import type { GatewayAgentInfo } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { AgentEnrollmentDialog } from "./AgentEnrollmentDialog";

export function PluginAgentsPanel({ deploymentId, canWrite }: {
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

  const columns: ResourceColumn<GatewayAgentInfo>[] = [
    {
      key: "name",
      label: t("gateway.pluginPacks.agentName"),
      rowHeader: true,
      cell: (agent) => (
        <span>
          <b>{agent.name}</b>
          <small className="f-muted">{agent.os ?? "—"} / {agent.arch ?? "—"}</small>
        </span>
      ),
    },
    {
      key: "status",
      label: t("gateway.pluginPacks.agentStatus"),
      cell: (agent) => <StatusBadge tone={agent.status === "revoked" ? "neutral" : agent.online ? "success" : "warning"}>
        {agent.status === "revoked"
          ? t("gateway.pluginPacks.agent.revoked")
          : agent.online
            ? t("gateway.pluginPacks.agent.online")
            : t("gateway.pluginPacks.agent.offline")}
      </StatusBadge>,
    },
    { key: "version", label: t("gateway.pluginPacks.agentVersion"), cell: (agent) => agent.agentVersion ?? "—" },
    { key: "lastSeen", label: t("gateway.pluginPacks.agentLastSeen"), cell: (agent) => formatDateTime(agent.lastSeenAt, lang) },
    {
      key: "certificate",
      label: t("gateway.pluginPacks.agentCertificate"),
      cell: (agent) => agent.certificateExpiresAt ? formatDateTime(agent.certificateExpiresAt, lang) : "—",
    },
    {
      key: "actions",
      label: "",
      cell: (agent) => canWrite && agent.status === "active" ? (
        <Button size="small" variant="danger" onClick={() => setRevoke({ id: agent.id, name: agent.name })}>
          {t("gateway.pluginPacks.revokeAgent")}
        </Button>
      ) : null,
    },
  ];

  return (
    <div>
      <div className="workspace-toolbar">
        {canWrite ? (
          <Button size="small" variant="primary" onClick={() => setEnrollOpen(true)}>
            <KeyRound size={16} aria-hidden="true" />{t("gateway.pluginPacks.enrollAgent")}
          </Button>
        ) : null}
        <a className="f-button f-button--small f-button--secondary" href="/api/gateway/agents/ca">
          {t("gateway.pluginPacks.downloadCa")}
        </a>
        <span className="f-muted">{t("gateway.pluginPacks.agentsHint")}</span>
      </div>

      {agents.isLoading ? (
        <TableSkeleton label={t("common.loading")} columns={4} rows={4} />
      ) : items.length === 0 ? (
        <EmptyState title={t("gateway.pluginPacks.noAgents")} description={t("gateway.pluginPacks.noAgentsHint")} />
      ) : (
        <ResourceTable caption={t("gateway.pluginPacks.tabAgents")} rows={items} columns={columns}
          rowKey={(agent) => agent.id} />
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
