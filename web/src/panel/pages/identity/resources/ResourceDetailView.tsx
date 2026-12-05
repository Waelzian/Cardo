import { ArrowLeft } from "lucide-react";
import type { ResourceDetail, ScopeInfo } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

export function ResourceDetailView({ resource, canWrite, onBack, onEdit, onCreateScope, onEditScope, onDeleteScope, onDelete }: {
  resource: ResourceDetail;
  canWrite: boolean;
  onBack: () => void;
  onEdit: () => void;
  onCreateScope: () => void;
  onEditScope: (scope: ScopeInfo) => void;
  onDeleteScope: (scope: ScopeInfo) => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const summary = resource.summary;

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("resources.backToList")}
      </Button>
      <WorkspaceHeading
        title={summary.displayName}
        description={summary.identifier}
        status={<StatusBadge tone={summary.enabled ? "success" : "neutral"}>
          {summary.enabled ? t("common.enabled") : t("common.disabled")}
        </StatusBadge>}
        actions={canWrite && (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            <Button variant="secondary" onClick={onCreateScope}>{t("resources.createScope")}</Button>
            <Button variant="danger" onClick={onDelete}>{t("common.delete")}</Button>
          </>
        )}
      />

      {resource.description ? <p className="f-notice">{resource.description}</p> : null}

      <dl className="f-meta">
        <div><dt>{t("resources.scopeCount")}</dt><dd>{summary.scopeCount}</dd></div>
        <div><dt>{t("resources.clientCount")}</dt><dd>{summary.clientCount}</dd></div>
        <div><dt>{t("resources.accessTokenLifetime")}</dt><dd>{resource.accessTokenLifetimeSeconds ?? "—"}</dd></div>
        <div>
          <dt>{t("resources.includeEmail")}</dt>
          <dd>{resource.includeEmailClaim ? t("common.enabled") : t("common.disabled")}</dd>
        </div>
        <div>
          <dt>{t("resources.includeGroups")}</dt>
          <dd>{resource.includeGroupsClaim ? t("common.enabled") : t("common.disabled")}</dd>
        </div>
        <div><dt>{t("common.created")}</dt><dd>{formatDateTime(summary.createdAt, lang)}</dd></div>
        <div><dt>{t("common.updated")}</dt><dd>{formatDateTime(summary.updatedAt, lang)}</dd></div>
        <div><dt>{t("common.id")}</dt><dd className="mono">{summary.id}</dd></div>
      </dl>

      <section className="workspace-subsection" aria-labelledby="resource-scopes">
        <h2 id="resource-scopes">{t("resources.scopes")}</h2>
        {resource.scopes.length === 0 ? (
          <p>{t("resources.noScopes")}</p>
        ) : (
          <ul className="workspace-list">
            {resource.scopes.map((scope) => (
              <li key={scope.id}>
                <span>
                  <b>{scope.name}</b>
                  <small>{scope.displayName}</small>
                </span>
                {canWrite ? (
                  <span className="workspace-inline-actions">
                    <Button size="small" variant="quiet" onClick={() => onEditScope(scope)}>{t("common.edit")}</Button>
                    <Button size="small" variant="danger" onClick={() => onDeleteScope(scope)}>{t("common.delete")}</Button>
                  </span>
                ) : null}
              </li>
            ))}
          </ul>
        )}
      </section>
    </article>
  );
}
