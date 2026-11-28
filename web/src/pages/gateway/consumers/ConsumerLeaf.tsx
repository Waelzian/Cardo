import type { GatewayConsumer } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { AdvancedPatchButton } from "../shared/AdvancedPatchButton";

export function ConsumerLeaf({
  consumer,
  canWrite,
  onEdit,
  onCredentials,
  onDelete,
}: {
  consumer: GatewayConsumer;
  canWrite: boolean;
  onEdit: () => void;
  onCredentials: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();

  return (
    <DetailLeaf
      recordLabel={`${t("gateway.consumers.leafRecord")} · ${consumer.id.slice(0, 8)}`}
      title={consumer.displayName}
      subtitle={consumer.username}
      status={{ status: consumer.enabled ? "active" : "disabled" }}
      footerLeft="gateway.consumers"
      footerRight={formatDateTime(consumer.updatedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>username</dt>
          <dd>{consumer.username}</dd>
        </div>
        <div>
          <dt>{t("gateway.consumers.group")}</dt>
          <dd>{consumer.consumerGroupName ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.consumers.credentials")}</dt>
          <dd className="tnum">{consumer.credentialCount}</dd>
        </div>
        <div>
          <dt>{t("gateway.consumers.bindings")}</dt>
          <dd className="tnum">{consumer.bindingCount}</dd>
        </div>
        <div>
          <dt>{t("common.created")}</dt>
          <dd className="tnum">{formatDateTime(consumer.createdAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("common.updated")}</dt>
          <dd className="tnum">{formatDateTime(consumer.updatedAt, lang)}</dd>
        </div>
      </dl>

      {canWrite ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onEdit}>
            {t("common.edit")}
          </button>
          <button type="button" className="btn btn-small" onClick={onCredentials}>
            {t("gateway.consumers.credentials")}
          </button>
          <AdvancedPatchButton
            deploymentId={consumer.deploymentId}
            kind="consumer"
            resourceId={consumer.username}
          />
          <button type="button" className="btn btn-small btn-quiet" onClick={onDelete}>
            {t("common.delete")}
          </button>
        </div>
      ) : null}

      <p className="hint">{t("gateway.consumers.credentialHint")}</p>
    </DetailLeaf>
  );
}
