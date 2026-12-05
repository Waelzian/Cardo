import { ArrowLeft } from "lucide-react";
import type { PluginMetadataItem } from "@/shared/api/types";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { AdvancedPatchButton } from "../shared/AdvancedPatchButton";
import type { NamedProperty, PluginJsonSchema } from "../shared/plugins/pluginSchema";
import { usePluginCopy } from "../shared/plugins/usePluginCopy";

export function PluginMetadataDetailView({
  current,
  schema,
  fields,
  probedAt,
  deploymentName,
  deploymentId,
  canWrite,
  onBack,
  onEdit,
  onDelete,
}: {
  current: PluginMetadataItem;
  schema: PluginJsonSchema | null;
  fields: NamedProperty[];
  probedAt: string | null;
  deploymentName: string;
  deploymentId: string;
  canWrite: boolean;
  onBack: () => void;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const copy = usePluginCopy();
  const configured = current.values !== null;

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.pluginMetadata.backToList")}
      </Button>
      <WorkspaceHeading
        title={copy.title({ name: current.plugin, displayName: current.displayName })}
        description={current.plugin}
        status={<StatusBadge tone={configured ? "success" : "warning"}>
          {configured ? t("gateway.pluginMetadata.configured") : t("gateway.pluginMetadata.notConfigured")}
        </StatusBadge>}
        actions={
          <>
            <Button variant="primary" onClick={onEdit} disabled={!canWrite}>{t("gateway.pluginMetadata.edit")}</Button>
            {canWrite ? (
              <AdvancedPatchButton deploymentId={deploymentId} kind="plugin_metadata" resourceId={current.plugin} />
            ) : null}
            <Button variant="danger" onClick={onDelete} disabled={!canWrite || !configured}>
              {t("gateway.pluginMetadata.delete")}
            </Button>
          </>
        }
      />

      {!canWrite ? <p className="f-field__hint">{t("gateway.pluginMetadata.readOnly")}</p> : null}

      <dl className="f-meta">
        <div><dt>{t("gateway.pluginMetadata.fields")}</dt><dd>{fields.length}</dd></div>
        <div><dt>{t("common.updated")}</dt><dd>{current.updatedAt ? formatDateTime(current.updatedAt, lang) : "—"}</dd></div>
        <div><dt>{t("gateway.pluginMetadata.summaryProbed")}</dt><dd>{probedAt ? formatDateTime(probedAt, lang) : "—"}</dd></div>
        <div><dt>{t("gateway.pluginMetadata.colStatus")}</dt><dd>
          <StatusBadge tone={configured ? "success" : "warning"}>
            {configured ? t("gateway.pluginMetadata.configured") : t("gateway.pluginMetadata.notConfigured")}
          </StatusBadge>
        </dd></div>
        <div><dt>{t("gateway.pluginMetadata.deployment")}</dt><dd>{deploymentName}</dd></div>
      </dl>

      <WorkspaceSection title={t("gateway.pluginMetadata.fields")}>
        {fields.length === 0 ? <p>{t("gateway.pluginMetadata.empty")}</p> : (
          <ul className="workspace-list">
            {fields.map((field) => (
              <li key={field.name}>
                <span>{copy.fieldLabel(current.plugin, field.name).label}</span>
                {schema?.required?.includes(field.name) ? <small>{t("common.required")}</small> : null}
              </li>
            ))}
          </ul>
        )}
      </WorkspaceSection>
    </article>
  );
}
