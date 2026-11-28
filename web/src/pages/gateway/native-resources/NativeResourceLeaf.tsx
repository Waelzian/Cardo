import type { NativeResource } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

/** 原生资源详情：主要读正文、引用与密钥路径；编辑与删除在页面层确认。 */
export function NativeResourceLeaf({
  resource,
  canWrite,
  onEdit,
  onDelete,
}: {
  resource: NativeResource;
  canWrite: boolean;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const body = JSON.stringify(resource.body ?? {}, null, 2);

  return (
    <DetailLeaf
      recordLabel={`${t("gateway.nativeResources.leafRecord")} · ${resource.kind}`}
      title={resource.resourceId}
      subtitle={t(`gateway.nativeResources.source.${resource.source}`)}
      status={{
        status: resource.enabled ? "active" : "disabled",
        label: t(`gateway.nativeResources.status.${resource.enabled ? "enabled" : "disabled"}`),
      }}
      footerLeft="gateway.native_resources"
      footerRight={formatDateTime(resource.updatedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("gateway.nativeResources.table.kind")}</dt>
          <dd>{resource.kind}</dd>
        </div>
        <div>
          <dt>{t("gateway.nativeResources.leaf.secretFields")}</dt>
          <dd className="tnum">{resource.secretFields.length}</dd>
        </div>
        <div>
          <dt>{t("gateway.nativeResources.table.source")}</dt>
          <dd>{t(`gateway.nativeResources.source.${resource.source}`)}</dd>
        </div>
        <div>
          <dt>{t("gateway.nativeResources.table.updated")}</dt>
          <dd className="tnum">{formatDateTime(resource.updatedAt, lang)}</dd>
        </div>
      </dl>

      <h3>{t("gateway.nativeResources.leaf.dependencies")}</h3>
      {resource.dependencies.length === 0 ? (
        <p className="hint">{t("gateway.nativeResources.leaf.none")}</p>
      ) : (
        <ul className="leaf-refs">
          {resource.dependencies.map((item) => (
            <li key={`${item.kind}:${item.resourceId}`} className="ref ref--medium">
              <i aria-hidden="true" />
              <span>{item.kind}</span>
              <b>{item.resourceId}</b>
            </li>
          ))}
        </ul>
      )}

      <h3>{t("gateway.nativeResources.dialog.secretFields")}</h3>
      {resource.secretFields.length === 0 ? (
        <p className="hint">{t("gateway.nativeResources.leaf.none")}</p>
      ) : (
        <ul className="leaf-refs">
          {resource.secretFields.map((field) => (
            <li key={field} className="ref ref--dim">
              <i aria-hidden="true" />
              <code className="plugin-code">{field}</code>
            </li>
          ))}
        </ul>
      )}

      <h3>{t("gateway.nativeResources.dialog.body")}</h3>
      <pre className="native-body tnum">{body}</pre>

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
    </DetailLeaf>
  );
}
