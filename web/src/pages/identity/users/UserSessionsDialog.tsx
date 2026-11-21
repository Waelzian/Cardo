import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { errorMessage, usersApi } from "@/api";
import { LoadingBlock } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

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

  return (
    <Modal
      title={t("users.sessionsTitle")}
      description={userName}
      wide
      onClose={onClose}
      footer={
        <button type="button" className="btn" onClick={onClose}>
          {t("common.close")}
        </button>
      }
    >
      {sessions.isLoading ? (
        <LoadingBlock label={t("common.loading")} />
      ) : sessions.data && sessions.data.length > 0 ? (
        <table className="data-table" style={{ width: "100%" }}>
          <thead>
            <tr>
              <th>{t("account.authMethod")}</th>
              <th>IP</th>
              <th>{t("account.lastSeen")}</th>
              <th>{t("common.expires")}</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {sessions.data.map((session) => (
              <tr key={session.id}>
                <td>
                  <div className="cell-primary">
                    <b>
                      {[session.browser, session.os].filter(Boolean).join(" · ") || session.device || "—"}
                    </b>
                    <span>{session.amr.join(", ") || session.authMethod}</span>
                  </div>
                </td>
                <td className="tnum">{session.ip ?? "—"}</td>
                <td className="tnum">{formatDateTime(session.lastSeenAt, lang)}</td>
                <td className="tnum">{formatDateTime(session.expiresAt, lang)}</td>
                <td className="cell-action">
                  {canRevoke ? (
                    <button
                      type="button"
                      className="btn btn-small btn-quiet"
                      onClick={() => revoke.mutate(session.id)}
                      disabled={revoke.isPending}
                    >
                      {t("account.revokeSession")}
                    </button>
                  ) : null}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : (
        <p className="muted" style={{ margin: 0 }}>
          {t("common.noResults")}
        </p>
      )}
    </Modal>
  );
}
