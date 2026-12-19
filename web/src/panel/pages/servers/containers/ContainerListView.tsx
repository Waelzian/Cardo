import { useMutation, useQuery } from "@tanstack/react-query";
import { ExternalLink, Pause, Play, RefreshCw, RotateCw, ScrollText, Square, Terminal, Trash2 } from "lucide-react";
import { useState, type ReactNode } from "react";
import { errorMessage, serversContainersApi } from "@/panel/api";
import { useSession } from "@/panel/hooks/panelSession";
import type { Server, ServerContainerSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { Modal } from "@/shared/components/ui/Modal";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { ExposeGatewayDialog } from "../../apps/ExposeGatewayDialog";
import { LogStreamPanel } from "../logs/LogStreamPanel";
import { supportsCapability } from "../serverCapabilities";
import { isOnline } from "../serverFormat";
import { ContainerDetailModal } from "./ContainerDetailModal";
import { ContainerExecDialog } from "./ContainerExecDialog";
import {
  containerHealthLabel,
  containerHealthTone,
  containerStateLabel,
  containerStateTone,
} from "./containerFormat";

type Action = "start" | "stop" | "restart" | "pause" | "unpause";

export function ContainerListView({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const canOperate = hasPermission(user, "servers.operate")
    && server.status === "active"
    && !server.readOnly;
  const canExec = hasPermission(user, "servers.terminal")
    && server.status === "active"
    && !server.readOnly
    && server.terminalEnabled
    && supportsCapability(server, "terminal")
    && supportsCapability(server, "container-ops")
    && isOnline(server);
  const [inspectId, setInspectId] = useState<string | null>(null);
  const [logsId, setLogsId] = useState<string | null>(null);
  const [execId, setExecId] = useState<string | null>(null);
  const [expose, setExpose] = useState<ServerContainerSummary | null>(null);
  const [remove, setRemove] = useState<ServerContainerSummary | null>(null);

  const list = useQuery({
    queryKey: ["container-workspace", server.id],
    queryFn: () => serversContainersApi.containers.list(server.id),
    refetchInterval: 10_000,
  });

  const act = useMutation({
    mutationFn: (input: { id: string; action: Action }) =>
      serversContainersApi.containers.action(server.id, input.id, input.action),
    onSuccess: (result) => {
      notify("success", result.message || t("containers.actionDone"));
      void list.refetch();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const destroy = useMutation({
    mutationFn: () => serversContainersApi.containers.action(server.id, remove!.id, "remove", {
      force: true,
      removeVolumes: false,
    }),
    onSuccess: () => {
      notify("success", t("containers.removed"));
      setRemove(null);
      void list.refetch();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (list.isLoading) {
    return <TableSkeleton label={t("common.loading")} rows={5} />;
  }

  if (list.isError && !list.data) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("containers.loadFailed")}</h2>
        <Button size="small" onClick={() => { void list.refetch(); }}>{t("common.retry")}</Button>
      </div>
    );
  }

  const items = list.data ?? [];
  if (items.length === 0) {
    return <EmptyState title={t("containers.empty")} description={t("containers.emptyHint")} />;
  }

  return (
    <div className="f-stack">
      <div className="containers-toolbar">
        <span className="f-field__hint">{t("containers.count", { count: items.length })}</span>
        <Button size="small" variant="quiet" onClick={() => { void list.refetch(); }}>
          <RefreshCw size={14} aria-hidden="true" />{t("common.refresh")}
        </Button>
      </div>

      <div className="containers-table" role="table">
        <div className="containers-row containers-row--head" role="row">
          <span role="columnheader">{t("containers.name")}</span>
          <span role="columnheader">{t("containers.state")}</span>
          <span role="columnheader">{t("containers.image")}</span>
          <span role="columnheader">{t("containers.ports")}</span>
          <span role="columnheader">{t("containers.stack")}</span>
          <span role="columnheader" className="containers-row__actions">{t("servers.actions")}</span>
        </div>

        {items.map((container) => {
          const running = container.state === "running";
          const paused = container.state === "paused";
          return (
            <div key={container.id} className="containers-row" role="row">
              <span role="cell" className="containers-name">
                <button type="button" className="containers-name__button" title={container.name}
                  onClick={() => setInspectId(container.id)}>
                  {container.name}
                </button>
                <small className="mono">{container.id.slice(0, 12)}</small>
              </span>
              <span role="cell" className="containers-status">
                <StatusBadge tone={containerStateTone(container.state)}>
                  {containerStateLabel(container.state, lang)}
                </StatusBadge>
                {container.health && container.health !== "" ? (
                  <StatusBadge tone={containerHealthTone(container.health)}>
                    {containerHealthLabel(container.health, lang)}
                  </StatusBadge>
                ) : null}
              </span>
              <span role="cell" className="mono containers-image" title={container.image}>{container.image}</span>
              <span role="cell" className="mono containers-ports" title={container.ports.map((port) => `${port.hostPort}:${port.containerPort}/${port.protocol}`).join(" ")}>
                {container.ports.length === 0
                  ? "—"
                  : container.ports.map((port) => `${port.hostPort}:${port.containerPort}/${port.protocol}`).join(" ")}
              </span>
              <span role="cell" className="mono containers-stack" title={container.stack || undefined}>{container.stack || "—"}</span>
              <span role="cell" className="containers-row__actions">
                <IconButton label={t("containers.action.logs")} onClick={() => setLogsId(container.id)}
                  icon={<ScrollText size={15} aria-hidden="true" />} />
                <IconButton label={t("containers.action.exec")} disabled={!running || !canExec}
                  onClick={() => setExecId(container.id)} icon={<Terminal size={15} aria-hidden="true" />} />
                {running ? (
                  <>
                    <IconButton label={t("containers.action.stop")} disabled={!canOperate}
                      onClick={() => act.mutate({ id: container.id, action: "stop" })}
                      icon={<Square size={14} aria-hidden="true" />} />
                    <IconButton label={t("containers.action.restart")} disabled={!canOperate}
                      onClick={() => act.mutate({ id: container.id, action: "restart" })}
                      icon={<RotateCw size={15} aria-hidden="true" />} />
                    <IconButton label={t("containers.action.pause")} disabled={!canOperate}
                      onClick={() => act.mutate({ id: container.id, action: "pause" })}
                      icon={<Pause size={15} aria-hidden="true" />} />
                  </>
                ) : paused ? (
                  <IconButton label={t("containers.action.unpause")} disabled={!canOperate}
                    onClick={() => act.mutate({ id: container.id, action: "unpause" })}
                    icon={<Play size={14} aria-hidden="true" />} />
                ) : (
                  <IconButton label={t("containers.action.start")} disabled={!canOperate}
                    onClick={() => act.mutate({ id: container.id, action: "start" })}
                    icon={<Play size={14} aria-hidden="true" />} />
                )}
                <IconButton label={t("containers.action.expose")} disabled={!canOperate || container.ports.length === 0}
                  onClick={() => setExpose(container)} icon={<ExternalLink size={15} aria-hidden="true" />} />
                <IconButton label={t("containers.action.remove")} disabled={!canOperate}
                  onClick={() => setRemove(container)} icon={<Trash2 size={15} aria-hidden="true" />} />
              </span>
            </div>
          );
        })}
      </div>

      {inspectId ? (
        <ContainerDetailModal serverId={server.id} containerId={inspectId} onClose={() => setInspectId(null)} />
      ) : null}

      {logsId ? (
        <Modal title={`${t("containers.action.logs")} · ${logsId.slice(0, 12)}`} wide onClose={() => setLogsId(null)}>
          <LogStreamPanel embedded serverId={server.id} source="container" target={logsId}
            title={logsId.slice(0, 12)} onClose={() => setLogsId(null)} />
        </Modal>
      ) : null}

      {execId ? (
        <ContainerExecDialog serverId={server.id} containerId={execId} onClose={() => setExecId(null)} />
      ) : null}

      {expose && expose.ports.length > 0 ? (
        <ExposeGatewayDialog
          source={{
            sourceType: "container",
            sourceId: expose.id,
            applicationName: `${server.name}-${expose.name}`,
            serverId: server.id,
            ports: expose.ports.map((port) => ({
              hostPort: port.hostPort,
              containerPort: port.containerPort,
              protocol: port.protocol,
              label: expose.name,
            })),
          }}
          onClose={() => setExpose(null)}
        />
      ) : null}

      {remove ? (
        <ConfirmDialog
          title={t("containers.removeTitle")}
          message={t("containers.removeConfirm", { name: remove.name })}
          confirmLabel={t("common.delete")}
          busy={destroy.isPending}
          onConfirm={() => destroy.mutate()}
          onClose={() => setRemove(null)}
        />
      ) : null}
    </div>
  );
}

function IconButton({ label, icon, disabled, onClick }: {
  label: string;
  icon: ReactNode;
  disabled?: boolean;
  onClick: () => void;
}) {
  return (
    <button type="button" className="node-app__action" title={label} aria-label={label}
      disabled={disabled} onClick={onClick}>
      {icon}
    </button>
  );
}
