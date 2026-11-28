import type { GatewayConsumerGroup } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { AdvancedPatchButton } from "../shared/AdvancedPatchButton";

export function ConsumerGroupLeaf({
  group,
  canWrite,
  onEdit,
  onDelete,
}: {
  group: GatewayConsumerGroup;
  canWrite: boolean;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const plugins = Object.keys(group.plugins);

  return (
    <DetailLeaf
      recordLabel={`${t("gateway.consumers.groupLeafRecord")} · ${group.id.slice(0, 8)}`}
      title={group.name}
      subtitle={group.description ?? undefined}
      status={{ status: group.enabled ? "active" : "disabled" }}
      footerLeft="gateway.consumer_groups"
      footerRight={formatDateTime(group.updatedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("gateway.consumers.title")}</dt>
          <dd className="tnum">{group.consumerCount}</dd>
        </div>
        <div>
          <dt>{t("gateway.consumers.bindings")}</dt>
          <dd className="tnum">{group.bindingCount}</dd>
        </div>
        <div>
          <dt>{t("common.created")}</dt>
          <dd className="tnum">{formatDateTime(group.createdAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("common.updated")}</dt>
          <dd className="tnum">{formatDateTime(group.updatedAt, lang)}</dd>
        </div>
      </dl>

      {canWrite ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onEdit}>
            {t("common.edit")}
          </button>
          <AdvancedPatchButton
            deploymentId={group.deploymentId}
            kind="consumer_group"
            resourceId={group.id}
          />
          <button type="button" className="btn btn-small btn-quiet" onClick={onDelete}>
            {t("common.delete")}
          </button>
        </div>
      ) : null}

      <h3>{t("gateway.consumers.groupPlugins")}</h3>
      {plugins.length === 0 ? (
        <p className="hint">{t("gateway.routes.pluginsEmpty")}</p>
      ) : (
        <ul className="leaf-refs">
          {plugins.map((plugin) => (
            <li key={plugin} className="ref ref--medium">
              <i aria-hidden="true" />
              <span>{plugin}</span>
              <b>{Object.keys(group.plugins[plugin] as Record<string, unknown>).length}</b>
            </li>
          ))}
        </ul>
      )}
    </DetailLeaf>
  );
}
