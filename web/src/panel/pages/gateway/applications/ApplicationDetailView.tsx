import { ArrowLeft } from "lucide-react";
import type { GatewayApplication } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

export function ApplicationDetailView({ application, canWrite, onBack, onEdit, onDelete }: {
  application: GatewayApplication;
  canWrite: boolean;
  onBack: () => void;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.applications.backToList")}
      </Button>
      <WorkspaceHeading
        title={application.name}
        description={application.description ?? undefined}
        status={<StatusBadge tone={application.enabled ? "success" : "neutral"}>
          {application.enabled ? t("common.enabled") : t("common.disabled")}
        </StatusBadge>}
        actions={canWrite && (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            <Button variant="danger" onClick={onDelete}>{t("common.delete")}</Button>
          </>
        )}
      />

      {!application.enabled ? <p className="f-notice">{t("gateway.applications.disabledHint")}</p> : null}

      <dl className="f-meta">
        <div>
          <dt>{t("gateway.applications.table.resource")}</dt>
          <dd>{application.resourceDisplayName ?? t("gateway.applications.noResource")}</dd>
        </div>
        <div>
          <dt>resource_identifier</dt>
          <dd className="mono">{application.resourceIdentifier ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.applications.table.routes")}</dt>
          <dd>{application.routeCount}</dd>
        </div>
        <div>
          <dt>{t("common.created")}</dt>
          <dd>{formatDateTime(application.createdAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("common.updated")}</dt>
          <dd>{formatDateTime(application.updatedAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("common.id")}</dt>
          <dd className="mono">{application.id}</dd>
        </div>
      </dl>

      <section className="workspace-subsection" aria-labelledby="application-routes">
        <h2 id="application-routes">{t("gateway.applications.routesHint")}</h2>
        <ul className="workspace-list">
          <li>
            <span>{t("gateway.routes.title")}</span>
            <b>{application.routeCount}</b>
          </li>
        </ul>
      </section>
    </article>
  );
}
