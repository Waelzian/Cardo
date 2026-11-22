import type { GatewayApplication } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

export function ApplicationLeaf({
  application,
  canWrite,
  onEdit,
  onDelete,
}: {
  application: GatewayApplication;
  canWrite: boolean;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();

  return (
    <DetailLeaf
      recordLabel={`${t("gateway.applications.leafRecord")} · ${application.id.slice(0, 8)}`}
      title={application.name}
      subtitle={application.description ?? undefined}
      status={{ status: application.enabled ? "active" : "disabled" }}
      footerLeft="gateway.applications"
      footerRight={formatDateTime(application.updatedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("gateway.applications.table.resource")}</dt>
          <dd>{application.resourceDisplayName ?? t("gateway.applications.noResource")}</dd>
        </div>
        <div>
          <dt>{t("gateway.applications.table.routes")}</dt>
          <dd className="tnum">{application.routeCount}</dd>
        </div>
        <div>
          <dt>resource_identifier</dt>
          <dd className="tnum">{application.resourceIdentifier ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("common.updated")}</dt>
          <dd className="tnum">{formatDateTime(application.updatedAt, lang)}</dd>
        </div>
      </dl>

      {!application.enabled ? <p className="hint">{t("gateway.applications.disabledHint")}</p> : null}

      {canWrite ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onEdit}>
            {t("common.edit")}
          </button>
          <button type="button" className="btn btn-small btn-quiet" onClick={onDelete}>
            {t("common.delete")}
          </button>
        </div>
      ) : null}

      <h3>{t("gateway.applications.routesHint")}</h3>
      <ul className="leaf-refs">
        <li className="ref ref--strong">
          <i aria-hidden="true" />
          <span>{t("gateway.routes.title")}</span>
          <b>{application.routeCount}</b>
        </li>
      </ul>
    </DetailLeaf>
  );
}
