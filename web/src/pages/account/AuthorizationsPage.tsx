import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, errorMessage } from "@/api";
import type { AuthorizedClient } from "@/api/types";
import { LoadingBlock } from "@/components/layout/Field";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

type Target = { client: AuthorizedClient; offline: boolean };

export function AuthorizationsPage() {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [target, setTarget] = useState<Target | null>(null);

  const authorizations = useQuery({
    queryKey: ["account-authorizations"],
    queryFn: accountApi.authorizations,
  });

  const revoke = useMutation({
    mutationFn: ({ client, offline }: Target) =>
      offline
        ? accountApi.revokeOfflineAccess(client.id, client.resourceIdentifier)
        : accountApi.revokeAuthorization(client.id),
    onSuccess: () => {
      notify("success", t("account.authorizationRevoked"));
      queryClient.invalidateQueries({ queryKey: ["account-authorizations"] });
      setTarget(null);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (authorizations.isLoading) {
    return <LoadingBlock label={t("common.loading")} />;
  }

  const rows = authorizations.data ?? [];

  return (
    <div className="stack">
      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("account.authorizationsTitle")}</h2>
            <p>{t("account.authorizationsSubtitle")}</p>
          </div>
        </header>
        <div className="section-body">
          {rows.length === 0 ? (
            <p className="muted" style={{ margin: 0 }}>{t("account.noAuthorizations")}</p>
          ) : (
            <div className="leaf-list">
              {rows.map((client) => {
                const offlineScope = client.scopes.find((scope) => scope.isOfflineAccess);
                return (
                  <div className="leaf-list-item" key={`${client.id}-${client.resourceIdentifier ?? ""}`}>
                    <div>
                      <b>
                        {client.displayName}
                        {client.preauthorized ? (
                          <span className="tag" style={{ marginLeft: 7 }}>
                            {t("clients.consentPreauthorized")}
                          </span>
                        ) : null}
                      </b>
                      <span>
                        {client.resourceDisplayName ?? client.resourceIdentifier ?? "—"}
                        {` · ${t("account.granted")} ${formatDateTime(client.grantedAt, lang)}`}
                      </span>
                      <div className="inline-list" style={{ marginTop: 6 }}>
                        {client.scopes.map((scope) => (
                          <span className="tag tag--dim" key={scope.name}>
                            {scope.name}
                          </span>
                        ))}
                      </div>
                    </div>
                    <div className="row" style={{ flexWrap: "nowrap" }}>
                      {offlineScope?.revocable ? (
                        <button
                          type="button"
                          className="btn btn-small btn-quiet"
                          onClick={() => setTarget({ client, offline: true })}
                        >
                          {t("account.revokeOffline")}
                        </button>
                      ) : null}
                      <button
                        type="button"
                        className="btn btn-small btn-quiet"
                        onClick={() => setTarget({ client, offline: false })}
                      >
                        {t("account.revokeAuthorization")}
                      </button>
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </div>
      </section>

      {target ? (
        <ConfirmDialog
          title={
            target.offline
              ? t("account.revokeOfflineConfirm")
              : t("account.revokeAuthorizationConfirm")
          }
          message={target.client.displayName}
          busy={revoke.isPending}
          onConfirm={() => revoke.mutate(target)}
          onClose={() => setTarget(null)}
        />
      ) : null}
    </div>
  );
}
