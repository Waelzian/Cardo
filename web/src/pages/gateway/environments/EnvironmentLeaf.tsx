import type { GatewayEnvironment } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

export function EnvironmentLeaf({
  environment,
  canWrite,
  onEdit,
  onDelete,
}: {
  environment: GatewayEnvironment;
  canWrite: boolean;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();

  return (
    <DetailLeaf
      recordLabel={`${t("gateway.environments.tabEnvironments")} · ${environment.id.slice(0, 8)}`}
      title={environment.name}
      subtitle={environment.description ?? undefined}
      footerLeft="control.environments"
      footerRight={formatDateTime(environment.updatedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("gateway.environments.deploymentCount")}</dt>
          <dd className="tnum">{environment.deploymentCount}</dd>
        </div>
        <div>
          <dt>{t("gateway.environments.sortOrder")}</dt>
          <dd className="tnum">{environment.sortOrder}</dd>
        </div>
        <div>
          <dt>{t("common.created")}</dt>
          <dd className="tnum">{formatDateTime(environment.createdAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("common.updated")}</dt>
          <dd className="tnum">{formatDateTime(environment.updatedAt, lang)}</dd>
        </div>
      </dl>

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

      <h3>{t("gateway.environments.table.deployments")}</h3>
      <p className="hint">{t("gateway.environments.subtitle")}</p>
    </DetailLeaf>
  );
}
