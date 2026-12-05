import { ArrowLeft } from "lucide-react";
import type { NativeResource } from "@/shared/api/types";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

export function NativeResourceDetailView({ resource, canWrite, onBack, onEdit, onDelete }: {
  resource: NativeResource;
  canWrite: boolean;
  onBack: () => void;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const body = JSON.stringify(resource.body ?? {}, null, 2);

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.nativeResources.backToList")}
      </Button>
      <WorkspaceHeading
        title={resource.resourceId}
        description={t(`gateway.nativeResources.source.${resource.source}`)}
        status={<StatusBadge tone={resource.enabled ? "success" : "neutral"}>
          {t(`gateway.nativeResources.status.${resource.enabled ? "enabled" : "disabled"}`)}
        </StatusBadge>}
        actions={canWrite && (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            <Button variant="danger" onClick={onDelete}>{t("common.delete")}</Button>
          </>
        )}
      />

      <dl className="f-meta">
        <div><dt>{t("gateway.nativeResources.table.kind")}</dt><dd>{resource.kind}</dd></div>
        <div><dt>{t("gateway.nativeResources.leaf.secretFields")}</dt><dd>{resource.secretFields.length}</dd></div>
        <div><dt>{t("gateway.nativeResources.table.source")}</dt><dd>{t(`gateway.nativeResources.source.${resource.source}`)}</dd></div>
        <div><dt>{t("gateway.nativeResources.table.updated")}</dt><dd>{formatDateTime(resource.updatedAt, lang)}</dd></div>
      </dl>

      <WorkspaceSection title={t("gateway.nativeResources.leaf.dependencies")}>
        {resource.dependencies.length === 0 ? <p>{t("gateway.nativeResources.leaf.none")}</p> : (
          <ul className="workspace-list">
            {resource.dependencies.map((item) => (
              <li key={`${item.kind}:${item.resourceId}`}>
                <span><StatusBadge>{item.kind}</StatusBadge> <span className="mono">{item.resourceId}</span></span>
              </li>
            ))}
          </ul>
        )}
      </WorkspaceSection>

      <WorkspaceSection title={t("gateway.nativeResources.dialog.secretFields")}>
        {resource.secretFields.length === 0 ? <p>{t("gateway.nativeResources.leaf.none")}</p> : (
          <code className="f-code-block">{resource.secretFields.join("\n")}</code>
        )}
      </WorkspaceSection>

      <WorkspaceSection title={t("gateway.nativeResources.dialog.body")}>
        <pre className="f-code-block">{body}</pre>
      </WorkspaceSection>
    </article>
  );
}
