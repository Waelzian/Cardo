import type { ResourceDetail, ScopeInfo } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

type Props = {
  resource: ResourceDetail;
  canWrite: boolean;
  onEdit: () => void;
  onCreateScope: () => void;
  onEditScope: (scope: ScopeInfo) => void;
  onDeleteScope: (scope: ScopeInfo) => void;
  onDelete: () => void;
};

export function ResourceLeaf({
  resource,
  canWrite,
  onEdit,
  onCreateScope,
  onEditScope,
  onDeleteScope,
  onDelete,
}: Props) {
  const { t, lang } = useI18n();
  const summary = resource.summary;

  return (
    <DetailLeaf
      recordLabel={`${t("resources.leafRecord")} · ${summary.id.slice(0, 8)}`}
      title={summary.displayName}
      subtitle={summary.identifier}
      status={{ status: summary.enabled ? "active" : "disabled" }}
      footerLeft="oidc.resources"
      footerRight={formatDateTime(summary.updatedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("resources.scopeCount")}</dt>
          <dd className="tnum">{summary.scopeCount}</dd>
        </div>
        <div>
          <dt>{t("resources.clientCount")}</dt>
          <dd className="tnum">{summary.clientCount}</dd>
        </div>
        <div>
          <dt>{t("resources.accessTokenLifetime")}</dt>
          <dd className="tnum">{resource.accessTokenLifetimeSeconds ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("common.created")}</dt>
          <dd className="tnum">{formatDateTime(summary.createdAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("resources.includeEmail")}</dt>
          <dd>{resource.includeEmailClaim ? t("common.enabled") : t("common.disabled")}</dd>
        </div>
        <div>
          <dt>{t("resources.includeGroups")}</dt>
          <dd>{resource.includeGroupsClaim ? t("common.enabled") : t("common.disabled")}</dd>
        </div>
      </dl>

      {resource.description ? (
        <p style={{ margin: "0 0 14px", color: "var(--ink-2)", fontSize: 11.5, lineHeight: 1.5 }}>
          {resource.description}
        </p>
      ) : null}

      {canWrite ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onEdit}>
            {t("common.edit")}
          </button>
          <button type="button" className="btn btn-small" onClick={onCreateScope}>
            {t("resources.createScope")}
          </button>
          <button type="button" className="btn btn-small btn-quiet" onClick={onDelete}>
            {t("common.delete")}
          </button>
        </div>
      ) : null}

      <h3>{t("resources.scopes")}</h3>
      {resource.scopes.length === 0 ? (
        <p className="muted" style={{ margin: 0, fontSize: 11.5 }}>
          {t("resources.noScopes")}
        </p>
      ) : (
        <div className="leaf-list">
          {resource.scopes.map((scope) => (
            <div className="leaf-list-item" key={scope.id}>
              <div>
                <b>{scope.name}</b>
                <span>{scope.displayName}</span>
              </div>
              {canWrite ? (
                <div className="row" style={{ flexWrap: "nowrap" }}>
                  <button
                    type="button"
                    className="btn btn-small btn-quiet"
                    onClick={() => onEditScope(scope)}
                  >
                    {t("common.edit")}
                  </button>
                  <button
                    type="button"
                    className="btn btn-small btn-quiet"
                    onClick={() => onDeleteScope(scope)}
                  >
                    {t("common.delete")}
                  </button>
                </div>
              ) : null}
            </div>
          ))}
        </div>
      )}
    </DetailLeaf>
  );
}
