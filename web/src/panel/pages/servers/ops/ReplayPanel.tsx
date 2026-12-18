import { useInfiniteQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, serversApi } from "@/panel/api";
import type { Server, TerminalSession } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { formatBytes } from "../serverFormat";
import { TabError } from "../ServerBits";
import { CastPlayerDialog } from "./CastPlayerDialog";

export function ReplayPanel({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canTerminal = hasPermission(user, "servers.terminal");
  const canCleanup = hasPermission(user, "servers.write") && canTerminal;
  const [playing, setPlaying] = useState<TerminalSession | null>(null);
  const [pendingDelete, setPendingDelete] = useState<TerminalSession | null>(null);

  const sessions = useInfiniteQuery({
    queryKey: ["server-sessions", server.id],
    queryFn: ({ pageParam }) => serversApi.terminalSessions(server.id, 50, pageParam),
    initialPageParam: undefined as string | undefined,
    getNextPageParam: (last) => last.nextCursor ?? undefined,
    enabled: canTerminal,
    refetchInterval: 15_000,
  });

  const remove = useMutation({
    mutationFn: (sessionId: string) => serversApi.deleteTerminalSession(server.id, sessionId),
    onSuccess: () => {
      notify("success", t("servers.ops.sessionDeleted"));
      setPendingDelete(null);
      setPlaying(null);
      queryClient.invalidateQueries({ queryKey: ["server-sessions", server.id] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (!canTerminal) {
    return <EmptyState title={t("servers.terminal.noPermission")} />;
  }

  if (sessions.isError && !sessions.data) {
    return <TabError onRetry={() => { void sessions.refetch(); }} />;
  }

  const items = sessions.data?.pages.flatMap((page) => page.items) ?? [];

  return (
    <>
      <WorkspaceSection title={t("servers.ops.sessions")} description={t("servers.ops.sessionsHint")}>
        {items.length === 0 ? (
          <EmptyState title={t("servers.ops.noSessions")} />
        ) : (
          <>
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
                  <div className="workspace-inline-actions">
                    {session.status === "closed" && session.bytesRecorded > 0 ? (
                      <Button size="small" variant="secondary" onClick={() => setPlaying(session)}>
                        {t("servers.ops.play")}
                      </Button>
                    ) : null}
                    {canCleanup && session.status === "closed" ? (
                      <Button size="small" variant="danger" onClick={() => setPendingDelete(session)}>
                        {t("common.delete")}
                      </Button>
                    ) : null}
                  </div>
                </li>
              ))}
            </ul>
            {sessions.hasNextPage ? (
              <div className="workspace-inline-actions">
                <Button
                  size="small"
                  variant="quiet"
                  disabled={sessions.isFetchingNextPage}
                  onClick={() => { void sessions.fetchNextPage(); }}
                >
                  {sessions.isFetchingNextPage ? t("common.loading") : t("servers.loadMore")}
                </Button>
              </div>
            ) : null}
          </>
        )}
      </WorkspaceSection>

      {playing ? (
        <CastPlayerDialog serverId={server.id} session={playing} onClose={() => setPlaying(null)} />
      ) : null}

      {pendingDelete ? (
        <ConfirmDialog
          title={t("servers.ops.deleteSessionTitle")}
          message={t("servers.ops.deleteSessionConfirm")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(pendingDelete.id)}
          onClose={() => setPendingDelete(null)}
        />
      ) : null}
    </>
  );
}
