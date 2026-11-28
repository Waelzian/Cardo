import { useEffect, useMemo, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { errorMessage, pluginMetadataApi } from "@/api";
import type { PluginMetadataItem } from "@/api/types";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useDeploymentScope } from "@/hooks/deploymentScope";
import { useI18n } from "@/i18n/I18nProvider";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { parseSchema, schemaProperties } from "../shared/plugins/pluginSchema";
import { usePluginCopy } from "../shared/plugins/usePluginCopy";
import { PluginMetadataEditor } from "./PluginMetadataEditor";
import { PluginMetadataLeaf } from "./PluginMetadataLeaf";
import { PluginMetadataTable } from "./PluginMetadataTable";

/**
 * 插件元数据页签：左侧是已探测插件的索引，右侧是同一插件的元数据叶片。
 * 保存只写草稿，发布后由现有发布链路写入 APISIX。
 */
export function PluginMetadataSection({
  deploymentName,
  items,
  probedAt,
  loading,
  error,
  canWrite,
}: {
  deploymentName: string;
  items: PluginMetadataItem[];
  probedAt: string | null;
  loading: boolean;
  error: unknown;
  canWrite: boolean;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const copy = usePluginCopy();
  const [search, setSearch] = useState("");
  const [selected, setSelected] = useState<string | null>(null);
  const [editing, setEditing] = useState<PluginMetadataItem | null>(null);
  const [confirm, setConfirm] = useState<PluginMetadataItem | null>(null);

  useEffect(() => {
    if (!scope.depId) {
      setSelected(null);
      return;
    }

    setSelected((current) => {
      if (current && items.some((item) => item.plugin === current)) {
        return current;
      }

      return (items.find((item) => item.values !== null) ?? items[0])?.plugin ?? null;
    });
  }, [items, scope.depId]);

  const filtered = useMemo(() => {
    const term = search.trim().toLowerCase();

    if (!term) {
      return items;
    }

    return items.filter((item) => {
      const summary = copy.summary({ name: item.plugin, displayName: item.displayName });
      return item.plugin.toLowerCase().includes(term)
        || item.displayName.toLowerCase().includes(term)
        || summary.toLowerCase().includes(term);
    });
  }, [items, search, copy]);

  const current = items.find((item) => item.plugin === selected) ?? null;
  const currentSchema = useMemo(
    () => (current ? parseSchema(current.schema) : null),
    [current],
  );
  const fields = useMemo(() => schemaProperties(currentSchema), [currentSchema]);

  const remove = useMutation({
    mutationFn: (plugin: string) => pluginMetadataApi.remove(scope.depId!, plugin),
    onSuccess: (_, plugin) => {
      notify("success", t("gateway.pluginMetadata.deleted"));
      setConfirm(null);
      if (selected === plugin) {
        setSelected(null);
      }
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  function invalidate() {
    queryClient.invalidateQueries({ queryKey: ["gateway-plugin-metadata", scope.depId] });
    queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
  }

  if (!scope.depId) {
    return (
      <div className="page-body">
        <section className="list-card">
          <GatewayScopeEmpty />
        </section>
        <aside className="leaf leaf-empty">
          <h2>{t("gateway.pluginMetadata.tab")}</h2>
          <p>{t("gateway.globalPlugins.noDeployment")}</p>
        </aside>
      </div>
    );
  }

  return (
    <>
      <div className="page-body">
        <PluginMetadataTable
          items={items}
          filtered={filtered}
          search={search}
          onSearch={setSearch}
          loading={loading}
          error={error}
          probedAt={probedAt}
          selected={selected}
          onSelect={setSelected}
          canWrite={canWrite}
          onEdit={setEditing}
        />
        <PluginMetadataLeaf
          current={current}
          schema={currentSchema}
          fields={fields}
          probedAt={probedAt}
          deploymentName={deploymentName}
          deploymentId={scope.depId ?? ""}
          canWrite={canWrite}
          onEdit={() => current && setEditing(current)}
          onDelete={() => current && setConfirm(current)}
        />
      </div>

      {editing ? (
        <PluginMetadataEditor
          deploymentId={scope.depId}
          item={editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            invalidate();
          }}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={t("gateway.pluginMetadata.deleteTitle")}
          message={t("gateway.pluginMetadata.deleteConfirm")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(confirm.plugin)}
          onClose={() => setConfirm(null)}
        />
      ) : null}
    </>
  );
}
