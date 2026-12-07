import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { errorMessage, usersApi } from "@/panel/api";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, TableSkeleton } from "@/shared/components/ui/Feedback";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import type { AccountSessionInfo } from "@/shared/api/types";

type Props = {
  userId: string;
  userName: string;
  canRevoke: boolean;
  onClose: () => void;
};

export function UserSessionsDialog({ userId, userName, canRevoke, onClose }: Props) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();

  const sessions = useQuery({
    queryKey: ["user-sessions", userId],
    queryFn: () => usersApi.sessions(userId),
  });

  const revoke = useMutation({
    mutationFn: (sid: string) => usersApi.revokeSession(userId, sid),
    onSuccess: () => {
      notify("success", t("account.sessionRevoked"));
      queryClient.invalidateQueries({ queryKey: ["user-sessions", userId] });
      queryClient.invalidateQueries({ queryKey: ["user", userId] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const columns: ResourceColumn<AccountSessionInfo>[] = [
    {
      key: "device",
      label: t("account.authMethod"),
      rowHeader: true,
      cell: (session) => (
        <div className="workspace-record">
          <b>{[session.browser, session.os].filter(Boolean).join(" · ") || session.device || "—"}</b>
          <small>{session.amr.join(", ") || session.authMethod}</small>
        </div>
      ),
    },
    { key: "ip", label: "IP", cell: (session) => session.ip ?? "—" },
    { key: "seen", label: t("account.lastSeen"), cell: (session) => formatDateTime(session.lastSeenAt, lang) },
    { key: "expires", label: t("common.expires"), cell: (session) => formatDateTime(session.expiresAt, lang) },
    {
      key: "action",
      label: "",
      cell: (session) => canRevoke ? (
        <Button size="small" variant="danger" busy={revoke.isPending && revoke.variables === session.id}
          onClick={() => revoke.mutate(session.id)}>
          {t("account.revokeSession")}
        </Button>
      ) : null,
    },
  ];

  return (
    <Modal
      title={t("users.sessionsTitle")}
      description={userName}
      wide
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      {sessions.isLoading ? (
        <TableSkeleton label={t("common.loading")} columns={4} rows={4} />
      ) : sessions.isError ? (
        <div className="f-load-error" role="alert">
          <p>{t("common.loadFailed")}</p>
          <Button size="small" onClick={() => { void sessions.refetch(); }}>{t("common.retry")}</Button>
        </div>
      ) : sessions.data && sessions.data.length > 0 ? (
        <ResourceTable caption={t("users.sessionsTitle")} rows={sessions.data} columns={columns}
          rowKey={(session) => session.id} />
      ) : (
        <EmptyState title={t("common.noResults")} plain />
      )}
    </Modal>
  );
}
