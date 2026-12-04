import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, errorMessage } from "@/portal/api";
import type { AuthorizedClient } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, ListSkeleton, StatusBadge } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import "./AccountWorkspace.css";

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
    return <ListSkeleton label={t("common.loading")} rows={5} />;
  }

  if (authorizations.isError && !authorizations.data) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("common.loadFailed")}</h2>
        <p>{errorMessage(authorizations.error)}</p>
        <Button size="small" onClick={() => { void authorizations.refetch(); }}>{t("common.retry")}</Button>
      </div>
    );
  }

  const rows = authorizations.data ?? [];

  return (
    <>
      <section className="f-workspace-section">
        <header className="account-section-head">
          <div>
            <h2>{t("account.authorizationsTitle")}</h2>
            <p>{t("account.authorizationsSubtitle")}</p>
          </div>
        </header>
        <div className="account-section-body">
          {rows.length === 0 ? (
            <EmptyState title={t("account.noAuthorizations")} />
          ) : (
            <div className="f-resource-scroll">
              <table className="f-resource-table">
                <thead>
                  <tr>
                    <th scope="col">{t("device.client")}</th>
                    <th scope="col">{t("device.resource")}</th>
                    <th scope="col">{t("resources.scopes")}</th>
                    <th scope="col">{t("account.granted")}</th>
                    <th scope="col"><span className="sr-only">{t("common.actions")}</span></th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((client) => {
                    const offlineScope = client.scopes.find((scope) => scope.isOfflineAccess);
                    return (
                      <tr key={`${client.id}-${client.resourceIdentifier ?? ""}`}>
                        <td>
                          <div className="account-list__record">
                            <strong>{client.displayName}</strong>
                            {client.preauthorized ? (
                              <small>{t("clients.consentPreauthorized")}</small>
                            ) : null}
                          </div>
                        </td>
                        <td>{client.resourceDisplayName ?? client.resourceIdentifier ?? "—"}</td>
                        <td>
                          <div className="account-table-badges">
                            {client.scopes.map((scope) => (
                              <StatusBadge key={scope.name}>{scope.name}</StatusBadge>
                            ))}
                          </div>
                        </td>
                        <td>{formatDateTime(client.grantedAt, lang)}</td>
                        <td>
                          <div className="account-list__actions">
                            {offlineScope?.revocable ? (
                              <Button size="small" variant="quiet" onClick={() => setTarget({ client, offline: true })}>
                                {t("account.revokeOffline")}
                              </Button>
                            ) : null}
                            <Button size="small" variant="quiet" onClick={() => setTarget({ client, offline: false })}>
                              {t("account.revokeAuthorization")}
                            </Button>
                          </div>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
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
    </>
  );
}
