import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { RefreshCw } from "lucide-react";
import { useState } from "react";
import { errorMessage, serversApi } from "@/panel/api";
import type { Server, ServerContainerInfo, ServerServiceInfo } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { TabError, TabToolbar } from "../ServerBits";
import { useServerCommand } from "../useServerCommand";

const SERVICE_ACTIONS = ["service.start", "service.stop", "service.restart"] as const;
const CONTAINER_ACTIONS = ["container.start", "container.stop", "container.restart"] as const;

export function ServerInventoryTab({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [logsFor, setLogsFor] = useState<ServerContainerInfo | null>(null);
  const canOperate = hasPermission(user, "servers.operate") && !server.readOnly;
  const command = useServerCommand(server.id);

  const inventory = useQuery({
    queryKey: ["server-inventory", server.id],
    queryFn: () => serversApi.inventory(server.id),
    refetchInterval: 15_000,
  });

  const refresh = useMutation({
    mutationFn: () => serversApi.refreshInventory(server.id),
    onSuccess: () => {
      notify("success", t("servers.inventory.refreshed"));
      // 刷新接口返回 202，代理随后上报；稍后拉取最新快照。
      window.setTimeout(() => {
        void queryClient.invalidateQueries({ queryKey: ["server-inventory", server.id] });
      }, 1500);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (inventory.isError && !inventory.data) {
    return <TabError onRetry={() => { void inventory.refetch(); }} />;
  }

  const data = inventory.data;
  const runAction = (action: string, target: string) => command.mutate({ action, target });

  const serviceColumns: ResourceColumn<ServerServiceInfo>[] = [
    { key: "name", label: t("servers.inventory.service"), rowHeader: true,
      cell: (row) => (
        <div className="workspace-record">
          <span className="servers-mono">{row.name}</span>
          {row.displayName ? <small>{row.displayName}</small> : null}
        </div>
      ) },
    { key: "status", label: t("servers.inventory.serviceStatus"),
      cell: (row) => <StatusBadge tone={row.status === "running" ? "success" : "neutral"}>{row.status}</StatusBadge> },
    { key: "description", label: t("servers.inventory.description"),
      cell: (row) => <span className="servers-mono">{row.description || "—"}</span> },
    { key: "actions", label: t("servers.actions"), cell: (row) => canOperate ? (
      <div className="workspace-inline-actions">
        {SERVICE_ACTIONS.map((action) => (
          <Button key={action} size="small" variant="quiet" busy={command.isPending}
            onClick={() => runAction(action, row.name)}>
            {t(action === "service.start" ? "servers.action.service.start"
              : action === "service.stop" ? "servers.action.service.stop"
                : "servers.action.service.restart")}
          </Button>
        ))}
      </div>
    ) : <span className="servers-empty-hint">—</span> },
  ];

  const containerColumns: ResourceColumn<ServerContainerInfo>[] = [
    { key: "name", label: t("servers.inventory.container"), rowHeader: true,
      cell: (row) => (
        <div className="workspace-record">
          <span>{row.name}</span>
          <small className="servers-mono">{row.image}</small>
        </div>
      ) },
    { key: "state", label: t("servers.inventory.serviceStatus"),
      cell: (row) => <StatusBadge tone={row.state === "running" ? "success" : "neutral"}>{row.state}</StatusBadge> },
    { key: "status", label: t("common.status"), cell: (row) => <span className="servers-mono">{row.status}</span> },
    { key: "actions", label: t("servers.actions"), cell: (row) => (
      <div className="workspace-inline-actions">
        <Button size="small" variant="quiet" onClick={() => setLogsFor(row)}>
          {t("servers.inventory.logs")}
        </Button>
        {canOperate ? CONTAINER_ACTIONS.map((action) => (
          <Button key={action} size="small" variant="quiet" busy={command.isPending}
            onClick={() => runAction(action, row.id)}>
            {t(action === "container.start" ? "servers.action.container.start"
              : action === "container.stop" ? "servers.action.container.stop"
                : "servers.action.container.restart")}
          </Button>
        )) : null}
      </div>
    ) },
  ];

  return (
    <>
      <TabToolbar>
        <Button size="small" variant="secondary" busy={refresh.isPending}
          onClick={() => refresh.mutate()}>
          <RefreshCw size={15} aria-hidden="true" />{t("servers.inventory.refresh")}
        </Button>
        <span className="servers-toolbar-spacer" />
        <span className="servers-note">
          {t("servers.inventory.collectedAt")}: {formatDateTime(data?.collectedAt, lang)}
        </span>
      </TabToolbar>

      {data && !data.online ? (
        <p className="servers-note" role="status">{t("servers.inventory.offline")}</p>
      ) : null}
      {data?.error ? <p className="servers-note" role="status">{data.error}</p> : null}

      <WorkspaceSection title={t("servers.inventory.services")}>
        {!data || data.services.length === 0 ? (
          <EmptyState title={data ? t("servers.inventory.noServices") : t("servers.inventory.noSnapshot")} />
        ) : (
          <ResourceTable caption={t("servers.inventory.services")} rows={data.services}
            columns={serviceColumns} rowKey={(row) => row.name} />
        )}
      </WorkspaceSection>

      <WorkspaceSection title={t("servers.inventory.containers")}>
        {!data || data.containers.length === 0 ? (
          <EmptyState title={data ? t("servers.inventory.noContainers") : t("servers.inventory.noSnapshot")} />
        ) : (
          <ResourceTable caption={t("servers.inventory.containers")} rows={data.containers}
            columns={containerColumns} rowKey={(row) => row.id} />
        )}
      </WorkspaceSection>

      {logsFor ? (
        <ContainerLogsDialog serverId={server.id} container={logsFor} onClose={() => setLogsFor(null)} />
      ) : null}
    </>
  );
}

function ContainerLogsDialog({ serverId, container, onClose }: {
  serverId: string;
  container: ServerContainerInfo;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const logs = useQuery({
    queryKey: ["server-container-logs", serverId, container.id],
    queryFn: () => serversApi.containerLogs(serverId, container.id, 300),
  });

  return (
    <Modal
      title={`${t("servers.inventory.logsTitle")} · ${container.name}`}
      wide
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      {logs.isLoading ? <p className="servers-note">{t("common.loading")}</p>
        : logs.isError ? <p className="servers-note">{errorMessage(logs.error)}</p>
          : logs.data?.text
            ? <pre className="servers-log-pre">{logs.data.text}</pre>
            : <p className="servers-note">{t("servers.inventory.logsEmpty")}</p>}
    </Modal>
  );
}
