import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, errorMessage } from "@/portal/api";
import type { AccountSessionInfo } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import "./AccountWorkspace.css";

export function SessionsPage() {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [target, setTarget] = useState<AccountSessionInfo | null>(null);

  const sessions = useQuery({ queryKey: ["account-sessions"], queryFn: accountApi.sessions });

  const revoke = useMutation({
    mutationFn: (sid: string) => accountApi.revokeSession(sid),
    onSuccess: () => {
      notify("success", t("account.sessionRevoked"));
      queryClient.invalidateQueries({ queryKey: ["account-sessions"] });
      queryClient.invalidateQueries({ queryKey: ["account-security"] });
      setTarget(null);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (sessions.isLoading) {
    return <TableSkeleton label={t("common.loading")} columns={4} rows={4} />;
  }

  if (sessions.isError && !sessions.data) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("common.loadFailed")}</h2>
        <p>{errorMessage(sessions.error)}</p>
        <Button size="small" onClick={() => { void sessions.refetch(); }}>{t("common.retry")}</Button>
      </div>
    );
  }

  const rows = sessions.data ?? [];
  const online = rows.filter((session) => session.active);
  const offline = rows.filter((session) => !session.active);

  const table = (list: AccountSessionInfo[]) => (
    <div className="f-resource-scroll">
      <table className="f-resource-table">
        <thead>
          <tr>
            <th scope="col">{t("account.authMethod")}</th>
            <th scope="col">{t("account.sessionState")}</th>
            <th scope="col">IP</th>
            <th scope="col">{t("account.lastSeen")}</th>
            <th scope="col">{t("common.created")}</th>
            <th scope="col">{t("common.expires")}</th>
            <th scope="col"><span className="sr-only">{t("common.actions")}</span></th>
          </tr>
        </thead>
        <tbody>
          {list.map((session) => (
            <tr key={session.id}>
              <td>
                <div className="account-list__record">
                  <strong>
                    {[session.browser, session.os].filter(Boolean).join(" · ")
                      || session.device
                      || "—"}
                  </strong>
                  <small>{session.amr.join(", ") || session.authMethod}</small>
                </div>
              </td>
              <td>
                <div className="account-table-badges">
                  <StatusBadge tone={session.active ? "success" : "neutral"}>
                    {session.active ? t("account.sessionActive") : t("account.sessionOffline")}
                  </StatusBadge>
                  {session.isCurrent ? <StatusBadge>{t("account.currentSession")}</StatusBadge> : null}
                  {!session.active && session.refreshable ? (
                    <StatusBadge tone="info">{t("account.sessionRefreshable")}</StatusBadge>
                  ) : null}
                </div>
              </td>
              <td>{session.ip ?? "—"}</td>
              <td>{formatDateTime(session.lastSeenAt, lang)}</td>
              <td>{formatDateTime(session.createdAt, lang)}</td>
              <td>{formatDateTime(session.expiresAt, lang)}</td>
              <td>
                {!session.isCurrent ? (
                  <Button size="small" variant="quiet" onClick={() => setTarget(session)}>
                    {t("account.revokeSession")}
                  </Button>
                ) : null}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );

  return (
    <>
      <section className="f-workspace-section">
        <header className="account-section-head">
          <div>
            <h2>{t("account.sessionsTitle")}</h2>
            <p>{t("account.sessionsSubtitle")}</p>
          </div>
        </header>
        <div className="account-section-body">
          {sessions.isError ? (
            <div className="f-form-error" role="alert">
              {errorMessage(sessions.error)}{" "}
              <Button size="small" variant="quiet" onClick={() => { void sessions.refetch(); }}>
                {t("common.retry")}
              </Button>
            </div>
          ) : null}

          {rows.length === 0 ? (
            !sessions.isError && <p className="f-muted">{t("common.noResults")}</p>
          ) : (
            <>
              {online.length > 0 ? table(online) : null}
              {offline.length > 0 ? (
                <div className="account-subsection">
                  <h2>{t("account.offlineSessionsTitle")}</h2>
                  <p>{t("account.offlineSessionsHint")}</p>
                  {table(offline)}
                </div>
              ) : null}
            </>
          )}
        </div>
      </section>

      {target ? (
        <ConfirmDialog
          title={t("account.revokeSessionConfirm")}
          message={[target.browser, target.os, target.ip].filter(Boolean).join(" · ")}
          busy={revoke.isPending}
          onConfirm={() => revoke.mutate(target.id)}
          onClose={() => setTarget(null)}
        />
      ) : null}
    </>
  );
}
