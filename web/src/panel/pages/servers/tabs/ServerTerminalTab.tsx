import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, serversApi, webSocketUrl } from "@/panel/api";
import type { Server } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { isOnline } from "../serverFormat";
import { TerminalView } from "../TerminalView";

type Active = { url: string; ticket: string; sessionId: string };

export function ServerTerminalTab({ server }: { server: Server }) {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [active, setActive] = useState<Active | null>(null);
  const canTerminal = hasPermission(user, "servers.terminal");

  const start = useMutation({
    mutationFn: () => serversApi.createTerminalSession(server.id, 120, 32),
    onSuccess: (ticket) => {
      setActive({
        url: webSocketUrl(ticket.webSocketUrl),
        ticket: ticket.ticket,
        sessionId: ticket.sessionId,
      });
      queryClient.invalidateQueries({ queryKey: ["server-sessions", server.id] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const handleClosed = () => {
    setActive(null);
    notify("info", t("servers.terminal.ended"));
    queryClient.invalidateQueries({ queryKey: ["server-sessions", server.id] });
  };

  if (!canTerminal) {
    return <EmptyState title={t("servers.terminal.noPermission")} />;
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
          <span className="servers-recording">{t("servers.terminal.recording")}</span>
          <span className="servers-toolbar-spacer" />
          <Button size="small" variant="danger" onClick={() => setActive(null)}>
            {t("servers.terminal.disconnect")}
          </Button>
        </div>
        <TerminalView key={active.sessionId} url={active.url} ticket={active.ticket} onClose={handleClosed} />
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
