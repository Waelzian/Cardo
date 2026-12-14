import { ArrowLeft } from "lucide-react";
import type { GatewayConsumer } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { AdvancedPatchButton } from "../shared/AdvancedPatchButton";

export function ConsumerDetailView({ consumer, canWrite, onBack, onEdit, onCredentials, onDelete }: {
  consumer: GatewayConsumer;
  canWrite: boolean;
  onBack: () => void;
  onEdit: () => void;
  onCredentials: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.consumers.backToList")}
      </Button>
      <WorkspaceHeading
        title={consumer.displayName}
        description={consumer.username}
        status={<StatusBadge tone={consumer.enabled ? "success" : "neutral"}>
          {consumer.enabled ? t("common.enabled") : t("common.disabled")}
        </StatusBadge>}
        actions={canWrite && (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            <Button variant="secondary" onClick={onCredentials}>{t("gateway.consumers.credentials")}</Button>
            <AdvancedPatchButton deploymentId={consumer.deploymentId} kind="consumer" resourceId={consumer.username} />
            <Button variant="danger" onClick={onDelete}>{t("common.delete")}</Button>
          </>
        )}
      />

      <dl className="f-meta">
        <div><dt>username</dt><dd className="mono">{consumer.username}</dd></div>
        <div><dt>{t("gateway.consumers.group")}</dt><dd>{consumer.consumerGroupName ?? "—"}</dd></div>
        <div><dt>{t("gateway.consumers.credentials")}</dt><dd>{consumer.credentialCount}</dd></div>
        <div><dt>{t("gateway.consumers.bindings")}</dt><dd>{consumer.bindingCount}</dd></div>
        <div><dt>{t("common.created")}</dt><dd>{formatDateTime(consumer.createdAt, lang)}</dd></div>
        <div><dt>{t("common.updated")}</dt><dd>{formatDateTime(consumer.updatedAt, lang)}</dd></div>
        <div><dt>{t("common.id")}</dt><dd className="mono">{consumer.id}</dd></div>
      </dl>

      <p className="f-field__hint">{t("gateway.consumers.credentialHint")}</p>
    </article>
  );
}
