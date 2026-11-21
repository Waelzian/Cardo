import type { ClientDetail } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

type Props = {
  client: ClientDetail;
  canWrite: boolean;
  onEdit: () => void;
  onCreateSecret: () => void;
  onRevokeSecret: (secretId: string, hint: string) => void;
  onDelete: () => void;
};

export function ClientLeaf({
  client,
  canWrite,
  onEdit,
  onCreateSecret,
  onRevokeSecret,
  onDelete,
}: Props) {
  const { t, lang } = useI18n();
  const summary = client.summary;

  return (
    <DetailLeaf
      recordLabel={`${t("clients.leafRecord")} · ${summary.id.slice(0, 8)}`}
      title={summary.displayName}
      subtitle={summary.clientId}
      status={{ status: summary.enabled ? "active" : "disabled" }}
      footerLeft="oidc.clients"
      footerRight={formatDateTime(summary.updatedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("clients.type")}</dt>
          <dd>{summary.type}</dd>
        </div>
        <div>
          <dt>{t("clients.consentMode")}</dt>
          <dd>{summary.consentMode === "preauthorized" ? t("clients.consentPreauthorized") : t("clients.consentUser")}</dd>
        </div>
        <div>
          <dt>{t("clients.allowOfflineAccess")}</dt>
          <dd>{summary.allowOfflineAccess ? t("common.enabled") : t("common.disabled")}</dd>
        </div>
        <div>
          <dt>{t("common.created")}</dt>
          <dd className="tnum">{formatDateTime(summary.createdAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("clients.grantTypes")}</dt>
          <dd>{summary.grantTypes.join(", ") || "—"}</dd>
        </div>
        <div>
          <dt>{t("clients.accessTokenLifetime")}</dt>
          <dd className="tnum">{client.accessTokenLifetimeSeconds ?? "—"}</dd>
        </div>
      </dl>

      {canWrite ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onEdit}>
            {t("common.edit")}
          </button>
          <button type="button" className="btn btn-small" onClick={onCreateSecret}>
            {t("clients.createSecret")}
          </button>
          <button type="button" className="btn btn-small btn-quiet" onClick={onDelete}>
            {t("common.delete")}
          </button>
        </div>
      ) : null}

      {client.warnings.length > 0 ? (
        <div className="stack" style={{ marginBottom: 14 }}>
          {client.warnings.map((warning) => (
            <div className="notice" key={warning}>
              {warning}
            </div>
          ))}
        </div>
      ) : null}

      <h3>{t("clients.redirectUris")}</h3>
      {client.redirectUris.length === 0 ? (
        <p className="muted" style={{ margin: 0, fontSize: 11.5 }}>
          {t("common.none")}
        </p>
      ) : (
        <div className="leaf-list">
          {client.redirectUris.map((uri) => (
            <div className="leaf-list-item" key={uri}>
              <div>
                <b className="mono" style={{ fontWeight: 400 }}>{uri}</b>
              </div>
            </div>
          ))}
        </div>
      )}

      <h3 style={{ marginTop: 16 }}>{t("clients.allowedScopes")}</h3>
      <div className="inline-list">
        {client.allowedScopes.length === 0 ? (
          <span className="muted">{t("common.none")}</span>
        ) : (
          client.allowedScopes.map((scope) => (
            <span className="tag" key={scope.id}>
              {scope.name}
            </span>
          ))
        )}
      </div>

      <h3 style={{ marginTop: 16 }}>{t("clients.secrets")}</h3>
      {client.secrets.length === 0 ? (
        <p className="muted" style={{ margin: 0, fontSize: 11.5 }}>
          {t("clients.noSecrets")}
        </p>
      ) : (
        <div className="leaf-list">
          {client.secrets.map((secret) => (
            <div className="leaf-list-item" key={secret.id}>
              <div>
                <b>{secret.hint}</b>
                <span>
                  {formatDateTime(secret.createdAt, lang)}
                  {secret.revokedAt ? ` · ${t("common.revoke")}` : ""}
                </span>
              </div>
              {canWrite && !secret.revokedAt ? (
                <button
                  type="button"
                  className="btn btn-small btn-quiet"
                  onClick={() => onRevokeSecret(secret.id, secret.hint)}
                >
                  {t("clients.revokeSecret")}
                </button>
              ) : null}
            </div>
          ))}
        </div>
      )}

      {client.allowedResources.length > 0 ? (
        <>
          <h3 style={{ marginTop: 16 }}>{t("clients.allowedResources")}</h3>
          <div className="inline-list">
            {client.allowedResources.map((resource) => (
              <span className="tag tag--dim" key={resource.id}>
                {resource.identifier}
              </span>
            ))}
          </div>
        </>
      ) : null}

      {client.postLogoutRedirectUris.length > 0 ? (
        <>
          <h3 style={{ marginTop: 16 }}>{t("clients.postLogoutRedirectUris")}</h3>
          <div className="leaf-list">
            {client.postLogoutRedirectUris.map((uri) => (
              <div className="leaf-list-item" key={uri}>
                <div>
                  <b className="mono" style={{ fontWeight: 400 }}>{uri}</b>
                </div>
              </div>
            ))}
          </div>
        </>
      ) : null}
    </DetailLeaf>
  );
}
