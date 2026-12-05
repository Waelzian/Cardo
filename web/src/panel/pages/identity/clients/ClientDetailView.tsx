import { ArrowLeft } from "lucide-react";
import type { ClientDetail } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

export function ClientDetailView({ client, canWrite, onBack, onEdit, onCreateSecret, onRevokeSecret, onDelete }: {
  client: ClientDetail;
  canWrite: boolean;
  onBack: () => void;
  onEdit: () => void;
  onCreateSecret: () => void;
  onRevokeSecret: (secretId: string, hint: string) => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const summary = client.summary;

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("clients.backToList")}
      </Button>
      <WorkspaceHeading
        title={summary.displayName}
        description={summary.clientId}
        status={<StatusBadge tone={summary.enabled ? "success" : "neutral"}>
          {summary.enabled ? t("common.enabled") : t("common.disabled")}
        </StatusBadge>}
        actions={canWrite && (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            <Button variant="secondary" onClick={onCreateSecret}>{t("clients.createSecret")}</Button>
            <Button variant="danger" onClick={onDelete}>{t("common.delete")}</Button>
          </>
        )}
      />

      {client.warnings.length > 0 ? (
        <div className="f-stack" role="status">
          {client.warnings.map((warning) => <p className="f-notice" key={warning}>{warning}</p>)}
        </div>
      ) : null}

      <dl className="f-meta">
        <div><dt>{t("clients.type")}</dt><dd>{summary.type}</dd></div>
        <div>
          <dt>{t("clients.consentMode")}</dt>
          <dd>{summary.consentMode === "preauthorized" ? t("clients.consentPreauthorized") : t("clients.consentUser")}</dd>
        </div>
        <div>
          <dt>{t("clients.allowOfflineAccess")}</dt>
          <dd>{summary.allowOfflineAccess ? t("common.enabled") : t("common.disabled")}</dd>
        </div>
        <div><dt>{t("clients.grantTypes")}</dt><dd>{summary.grantTypes.join(", ") || "—"}</dd></div>
        <div><dt>{t("clients.accessTokenLifetime")}</dt><dd>{client.accessTokenLifetimeSeconds ?? "—"}</dd></div>
        <div><dt>{t("common.created")}</dt><dd>{formatDateTime(summary.createdAt, lang)}</dd></div>
        <div><dt>{t("common.updated")}</dt><dd>{formatDateTime(summary.updatedAt, lang)}</dd></div>
        <div><dt>{t("common.id")}</dt><dd className="mono">{summary.id}</dd></div>
      </dl>

      <section className="workspace-subsection" aria-labelledby="client-redirects">
        <h2 id="client-redirects">{t("clients.redirectUris")}</h2>
        {client.redirectUris.length === 0 ? <p>{t("common.none")}</p> : (
          <ul className="workspace-list">
            {client.redirectUris.map((uri) => <li key={uri}><span className="mono">{uri}</span></li>)}
          </ul>
        )}
      </section>

      <section className="workspace-subsection" aria-labelledby="client-scopes">
        <h2 id="client-scopes">{t("clients.allowedScopes")}</h2>
        {client.allowedScopes.length === 0 ? <p>{t("common.none")}</p> : (
          <div className="workspace-tags">
            {client.allowedScopes.map((scope) => <StatusBadge key={scope.id}>{scope.name}</StatusBadge>)}
          </div>
        )}
      </section>

      <section className="workspace-subsection" aria-labelledby="client-secrets">
        <h2 id="client-secrets">{t("clients.secrets")}</h2>
        {client.secrets.length === 0 ? <p>{t("clients.noSecrets")}</p> : (
          <ul className="workspace-list">
            {client.secrets.map((secret) => (
              <li key={secret.id}>
                <span>
                  <b>{secret.hint}</b>
                  <small>{formatDateTime(secret.createdAt, lang)}{secret.revokedAt ? ` · ${t("common.revoked")}` : ""}</small>
                </span>
                {canWrite && !secret.revokedAt ? (
                  <Button size="small" variant="danger" onClick={() => onRevokeSecret(secret.id, secret.hint)}>
                    {t("clients.revokeSecret")}
                  </Button>
                ) : null}
              </li>
            ))}
          </ul>
        )}
      </section>

      {client.allowedResources.length > 0 ? (
        <section className="workspace-subsection" aria-labelledby="client-resources">
          <h2 id="client-resources">{t("clients.allowedResources")}</h2>
          <div className="workspace-tags">
            {client.allowedResources.map((resource) => <StatusBadge key={resource.id}>{resource.identifier}</StatusBadge>)}
          </div>
        </section>
      ) : null}

      {client.postLogoutRedirectUris.length > 0 ? (
        <section className="workspace-subsection" aria-labelledby="client-post-logout">
          <h2 id="client-post-logout">{t("clients.postLogoutRedirectUris")}</h2>
          <ul className="workspace-list">
            {client.postLogoutRedirectUris.map((uri) => <li key={uri}><span className="mono">{uri}</span></li>)}
          </ul>
        </section>
      ) : null}
    </article>
  );
}
