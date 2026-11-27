import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, errorMessage } from "@/api";
import type { AccountSessionInfo } from "@/api/types";
import { LoadingBlock } from "@/components/layout/Field";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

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
    return <LoadingBlock label={t("common.loading")} />;
  }

  const rows = sessions.data ?? [];
  const online = rows.filter((session) => session.active);
  const offline = rows.filter((session) => !session.active);

  const table = (list: AccountSessionInfo[]) => (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th>{t("account.authMethod")}</th>
            <th>{t("account.sessionState")}</th>
            <th>IP</th>
            <th>{t("account.lastSeen")}</th>
            <th>{t("common.created")}</th>
            <th>{t("common.expires")}</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {list.map((session) => (
            <tr key={session.id}>
              <td>
                <div className="cell-primary">
                  <b>
                    {[session.browser, session.os].filter(Boolean).join(" · ")
                      || session.device
                      || "—"}
                    {session.isCurrent ? (
                      <span className="tag" style={{ marginLeft: 7 }}>
                        {t("account.currentSession")}
                      </span>
                    ) : null}
                  </b>
                  <span>{session.amr.join(", ") || session.authMethod}</span>
                </div>
              </td>
              <td>
                <span className="tag">
                  {session.active ? t("account.sessionActive") : t("account.sessionOffline")}
                </span>
                {!session.active && session.refreshable ? (
                  <span className="hint"> {t("account.sessionRefreshable")}</span>
                ) : null}
              </td>
              <td className="tnum">{session.ip ?? "—"}</td>
              <td className="tnum">{formatDateTime(session.lastSeenAt, lang)}</td>
              <td className="tnum">{formatDateTime(session.createdAt, lang)}</td>
              <td className="tnum">{formatDateTime(session.expiresAt, lang)}</td>
              <td className="cell-action">
                {!session.isCurrent ? (
                  <button
                    type="button"
                    className="btn btn-small btn-quiet"
                    onClick={() => setTarget(session)}
                  >
                    {t("account.revokeSession")}
                  </button>
                ) : null}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );

  return (
    <div className="portal-grid">
      <section className="section span-2">
        <header className="section-head">
          <div>
            <h2>{t("account.sessionsTitle")}</h2>
            <p>{t("account.sessionsSubtitle")}</p>
          </div>
        </header>
        <div className="section-body" style={{ padding: 0 }}>
          {rows.length === 0 ? (
            <p className="muted" style={{ margin: 0, padding: 16 }}>{t("common.noResults")}</p>
          ) : (
            <>
              {online.length > 0 ? table(online) : null}
              {offline.length > 0 ? (
                <>
                  <h3 style={{ margin: "18px 16px 6px" }}>{t("account.offlineSessionsTitle")}</h3>
                  <p className="hint" style={{ margin: "0 16px 8px" }}>
                    {t("account.offlineSessionsHint")}
                  </p>
                  {table(offline)}
                </>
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
    </div>
  );
}
