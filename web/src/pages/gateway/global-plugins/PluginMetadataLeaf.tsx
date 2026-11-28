import type { PluginMetadataItem } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { AdvancedPatchButton } from "../shared/AdvancedPatchButton";
import type { NamedProperty, PluginJsonSchema } from "../shared/plugins/pluginSchema";
import { usePluginCopy } from "../shared/plugins/usePluginCopy";

/** 选中插件的元数据叶片：状态、字段清单与草稿操作。 */
export function PluginMetadataLeaf({
  current,
  schema,
  fields,
  probedAt,
  deploymentName,
  deploymentId,
  canWrite,
  onEdit,
  onDelete,
}: {
  current: PluginMetadataItem | null;
  schema: PluginJsonSchema | null;
  fields: NamedProperty[];
  probedAt: string | null;
  deploymentName: string;
  deploymentId: string;
  canWrite: boolean;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const copy = usePluginCopy();

  return (
    <DetailLeaf
      recordLabel={t("gateway.pluginMetadata.tab")}
      title={current?.displayName ?? deploymentName}
      subtitle={current?.plugin}
      status={
        current
          ? {
              status: current.values !== null ? "active" : "pending",
              label: current.values !== null
                ? t("gateway.pluginMetadata.configured")
                : t("gateway.pluginMetadata.notConfigured"),
            }
          : undefined
      }
      footerLeft="gateway.plugin_metadata"
      footerRight={current?.updatedAt ? formatDateTime(current.updatedAt, lang) : "—"}
    >
      {!current ? (
        <p className="hint">{t("gateway.pluginMetadata.leafEmpty")}</p>
      ) : (
        <>
          <div className="leaf-actions">
            <button
              type="button"
              className="btn btn-primary btn-small"
              disabled={!canWrite}
              onClick={onEdit}
            >
              {t("gateway.pluginMetadata.edit")}
            </button>
            <button
              type="button"
              className="btn btn-ghost btn-small"
              disabled={!canWrite || current.values === null}
              onClick={onDelete}
            >
              {t("gateway.pluginMetadata.delete")}
            </button>
            <AdvancedPatchButton
              deploymentId={deploymentId}
              kind="plugin_metadata"
              resourceId={current.plugin}
            />
          </div>

          {!canWrite ? <p className="hint">{t("gateway.pluginMetadata.readOnly")}</p> : null}

          <dl className="leaf-meta">
            <div>
              <dt>{t("gateway.pluginMetadata.fields")}</dt>
              <dd className="tnum">{fields.length}</dd>
            </div>
            <div>
              <dt>{t("common.updated")}</dt>
              <dd className="tnum">
                {current.updatedAt ? formatDateTime(current.updatedAt, lang) : "—"}
              </dd>
            </div>
            <div>
              <dt>{t("gateway.pluginMetadata.summaryProbed")}</dt>
              <dd className="tnum">{probedAt ? formatDateTime(probedAt, lang) : "—"}</dd>
            </div>
            <div>
              <dt>{t("gateway.pluginMetadata.colStatus")}</dt>
              <dd>
                <StatusMark
                  status={current.values !== null ? "active" : "pending"}
                  label={
                    current.values !== null
                      ? t("gateway.pluginMetadata.configured")
                      : t("gateway.pluginMetadata.notConfigured")
                  }
                />
              </dd>
            </div>
          </dl>

          <h3>{t("gateway.pluginMetadata.fields")}</h3>
          {fields.length === 0 ? (
            <p className="hint">{t("gateway.pluginMetadata.empty")}</p>
          ) : (
            <ul className="leaf-refs">
              {fields.map((field) => (
                <li key={field.name} className="ref ref--dim">
                  <i aria-hidden="true" />
                  <span>{copy.fieldLabel(current.plugin, field.name).label}</span>
                  <b>{schema?.required?.includes(field.name) ? t("common.required") : ""}</b>
                </li>
              ))}
            </ul>
          )}
        </>
      )}
    </DetailLeaf>
  );
}
