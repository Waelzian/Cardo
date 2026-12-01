import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { serversApi } from "@/api";
import type { Server, TerminalSession } from "@/api/types";
import { WorkspaceSection } from "@/components/layout/FocusWorkspace";
import { Button } from "@/components/ui/Button";
import { EmptyState, StatusBadge } from "@/components/ui/Feedback";
import { useI18n } from "@/i18n/I18nProvider";
import { formatBytes } from "../serverFormat";
import { TabError } from "../ServerBits";
import { CastPlayerDialog } from "./CastPlayerDialog";

export function ReplayPanel({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const [playing, setPlaying] = useState<TerminalSession | null>(null);

  const sessions = useQuery({
    queryKey: ["server-sessions", server.id],
    queryFn: () => serversApi.terminalSessions(server.id),
    refetchInterval: 15_000,
  });

  if (sessions.isError && !sessions.data) {
    return <TabError onRetry={() => { void sessions.refetch(); }} />;
  }

  const items = sessions.data?.items ?? [];

  return (
    <>
      <WorkspaceSection title={t("servers.ops.sessions")} description={t("servers.ops.sessionsHint")}>
        {items.length === 0 ? (
          <EmptyState title={t("servers.ops.noSessions")} />
        ) : (
          <ul className="servers-session-list">
            {items.map((session) => (
              <li key={session.id}>
                <div className="servers-session-meta">
                  <span>
                    <StatusBadge tone={session.status === "open" ? "info" : "neutral"}>
                      {t(session.status === "open" ? "servers.ops.sessionStatus.open" : "servers.ops.sessionStatus.closed")}
                    </StatusBadge>{" "}
                    <span className="servers-mono">{session.shell}</span>
                  </span>
                  <small>
                    {t("servers.ops.sessionBy")}: {session.openedByName ?? "—"} ·{" "}
                    {new Date(session.openedAt).toLocaleString(lang === "zh" ? "zh-CN" : "en-GB", { hour12: false })}
                  </small>
                  <small>
                    {t("servers.ops.sessionBytes")}: {formatBytes(session.bytesRecorded)}
                    {session.endedAt ? ` · ${t("servers.ops.sessionEndedAt")}: ${
                      new Date(session.endedAt).toLocaleString(lang === "zh" ? "zh-CN" : "en-GB", { hour12: false })
                    }` : ""}
                  </small>
                </div>
                {session.status === "closed" && session.bytesRecorded > 0 ? (
                  <Button size="small" variant="secondary" onClick={() => setPlaying(session)}>
                    {t("servers.ops.play")}
                  </Button>
                ) : null}
              </li>
            ))}
          </ul>
        )}
      </WorkspaceSection>

      {playing ? (
        <CastPlayerDialog serverId={server.id} session={playing} onClose={() => setPlaying(null)} />
      ) : null}
    </>
  );
}
