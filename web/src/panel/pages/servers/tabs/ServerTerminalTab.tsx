import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Eraser, RotateCcw, Wifi, WifiOff } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { errorMessage, serversApi, webSocketUrl } from "@/panel/api";
import type { Server } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { capabilityUnavailable, supportsCapability } from "../serverCapabilities";
import { isOnline } from "../serverFormat";
import { closeOrphanTicket } from "../terminalTicket";
import { TerminalView, type TerminalStatus } from "../TerminalView";

type Active = { url: string; ticket: string; sessionId: string };

export function ServerTerminalTab({ server }: { server: Server }) {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [active, setActive] = useState<Active | null>(null);
  const [ended, setEnded] = useState(false);
  const [status, setStatus] = useState<TerminalStatus | null>(null);
  const [clearToken, setClearToken] = useState(0);
  const canTerminal = hasPermission(user, "servers.terminal");
  const aliveRef = useRef(true);
  const operationRef = useRef(0);

  useEffect(() => {
    aliveRef.current = true;
    return () => {
      aliveRef.current = false;
      operationRef.current += 1;
    };
  }, []);

  const start = useMutation({
    mutationFn: async () => {
      const generation = operationRef.current;
      const ticket = await serversApi.createTerminalSession(server.id, 120, 32);
      return { ticket, generation };
    },
    onSuccess: ({ ticket, generation }) => {
      if (!aliveRef.current || generation !== operationRef.current) {
        closeOrphanTicket(ticket);
        return;
      }
      setActive({
        url: webSocketUrl(ticket.webSocketUrl),
        ticket: ticket.ticket,
        sessionId: ticket.sessionId,
      });
      setEnded(false);
      setStatus(null);
      queryClient.invalidateQueries({ queryKey: ["server-sessions", server.id] });
    },
    onError: (error) => {
      if (aliveRef.current) {
        notify("error", errorMessage(error));
      }
    },
  });

  const disconnect = () => {
    operationRef.current += 1;
    setActive(null);
    setEnded(false);
    setStatus(null);
  };

  const handleClosed = () => {
    setEnded(true);
    notify("info", t("servers.terminal.ended"));
    queryClient.invalidateQueries({ queryKey: ["server-sessions", server.id] });
  };

  if (!canTerminal) {
    return <EmptyState title={t("servers.terminal.noPermission")} />;
  }

  if (!supportsCapability(server, "terminal")) {
    const reason = capabilityUnavailable(t, server, "terminal");
    return <EmptyState title={reason.title} description={reason.description} />;
  }

  if (!server.terminalEnabled) {
    return <EmptyState title={t("servers.terminal.disabled")} description={t("servers.terminal.disabledHint")} />;
  }

  if (server.readOnly) {
    return <EmptyState title={t("servers.terminal.readOnly")} />;
  }

  if (!isOnline(server) && !active) {
    return <EmptyState title={t("servers.terminal.offline")} />;
  }

  if (active) {
    return (
      <div className="servers-terminal-shell">
        <div className="servers-terminal-bar">
          <h3>{t("servers.terminal.title")}</h3>
          <StatusBadge tone={status?.connected ? "success" : "danger"}>
            {status?.connected
              ? <><Wifi size={13} aria-hidden="true" />{t("servers.terminal.connected")}</>
              : <><WifiOff size={13} aria-hidden="true" />{t("servers.terminal.disconnected")}</>}
          </StatusBadge>
          <span className="servers-mono servers-terminal-metric">
            {t("servers.terminal.rtt")}: {status?.rttMs !== null && status?.rttMs !== undefined
              ? `${status.rttMs} ms`
              : "—"}
          </span>
          <span className="servers-mono servers-terminal-metric">
            {status ? `${status.cols}×${status.rows}` : "—"}
          </span>
          <span className="servers-recording">{t("servers.terminal.recording")}</span>
          <span className="servers-toolbar-spacer" />
          <Button size="small" variant="quiet" onClick={() => setClearToken((value) => value + 1)}>
            <Eraser size={15} aria-hidden="true" />{t("servers.terminal.clear")}
          </Button>
          {ended ? (
            <Button size="small" variant="primary" busy={start.isPending}
              onClick={() => start.mutate()}>
              <RotateCcw size={15} aria-hidden="true" />{t("servers.terminal.reconnect")}
            </Button>
          ) : null}
          <Button size="small" variant="danger" onClick={disconnect}>
            {t("servers.terminal.disconnect")}
          </Button>
        </div>
        {ended ? (
          <p className="servers-note" role="status">{t("servers.terminal.reconnectHint")}</p>
        ) : null}
        <TerminalView
          key={active.sessionId}
          url={active.url}
          ticket={active.ticket}
          clearToken={clearToken}
          onClose={handleClosed}
          onStatus={setStatus}
        />
      </div>
    );
  }

  return (
    <WorkspaceSection title={t("servers.terminal.title")}>
      <p className="servers-note">{t("servers.terminal.description")}</p>
      <Button variant="primary" busy={start.isPending} onClick={() => start.mutate()}>
        {start.isPending ? t("servers.terminal.opening") : t("servers.terminal.open")}
      </Button>
    </WorkspaceSection>
  );
}
