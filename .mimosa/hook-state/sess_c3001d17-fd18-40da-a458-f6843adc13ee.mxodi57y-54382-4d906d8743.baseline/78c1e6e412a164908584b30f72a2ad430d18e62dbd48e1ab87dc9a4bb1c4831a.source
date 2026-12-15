import { ArrowLeft } from "lucide-react";
import type { GatewayConsumerGroup } from "@/shared/api/types";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { AdvancedPatchButton } from "../shared/AdvancedPatchButton";

export function ConsumerGroupDetailView({ group, canWrite, onBack, onEdit, onDelete }: {
  group: GatewayConsumerGroup;
  canWrite: boolean;
  onBack: () => void;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const plugins = Object.keys(group.plugins);

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.consumers.backToList")}
      </Button>
      <WorkspaceHeading
        title={group.name}
        description={group.description ?? undefined}
        status={<StatusBadge tone={group.enabled ? "success" : "neutral"}>
          {group.enabled ? t("common.enabled") : t("common.disabled")}
        </StatusBadge>}
        actions={canWrite && (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            <AdvancedPatchButton deploymentId={group.deploymentId} kind="consumer_group" resourceId={group.id} />
            <Button variant="danger" onClick={onDelete}>{t("common.delete")}</Button>
          </>
        )}
      />

      <dl className="f-meta">
        <div><dt>{t("gateway.consumers.title")}</dt><dd>{group.consumerCount}</dd></div>
        <div><dt>{t("gateway.consumers.bindings")}</dt><dd>{group.bindingCount}</dd></div>
        <div><dt>{t("common.created")}</dt><dd>{formatDateTime(group.createdAt, lang)}</dd></div>
        <div><dt>{t("common.updated")}</dt><dd>{formatDateTime(group.updatedAt, lang)}</dd></div>
        <div><dt>{t("common.id")}</dt><dd className="mono">{group.id}</dd></div>
      </dl>

      <WorkspaceSection title={t("gateway.consumers.groupPlugins")}>
        {plugins.length === 0 ? <p>{t("gateway.routes.pluginsEmpty")}</p> : (
          <ul className="workspace-list">
            {plugins.map((plugin) => (
              <li key={plugin}>
                <span className="mono">{plugin}</span>
                <b>{Object.keys(group.plugins[plugin] as Record<string, unknown>).length}</b>
              </li>
            ))}
          </ul>
        )}
      </WorkspaceSection>
    </article>
  );
}
