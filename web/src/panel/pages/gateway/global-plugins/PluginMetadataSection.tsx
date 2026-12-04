import { useEffect, useMemo, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { errorMessage, pluginMetadataApi } from "@/panel/api";
import type { PluginMetadataItem } from "@/shared/api/types";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { parseSchema, schemaProperties } from "../shared/plugins/pluginSchema";
import { usePluginCopy } from "../shared/plugins/usePluginCopy";
import { PluginMetadataDetailView } from "./PluginMetadataDetailView";
import { PluginMetadataEditor } from "./PluginMetadataEditor";
import { PluginMetadataTable } from "./PluginMetadataTable";

type View = { kind: "list" } | { kind: "detail"; plugin: string };

/**
 * 插件元数据页签：已探测插件索引与同一插件的元数据详情。
 * 保存只写草稿，发布后由现有发布链路写入 APISIX。
 */
export function PluginMetadataSection({ deploymentName, items, probedAt, loading, error, canWrite }: {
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
  const [view, setView] = useState<View>({ kind: "list" });
  const [editing, setEditing] = useState<PluginMetadataItem | null>(null);
  const [confirm, setConfirm] = useState<PluginMetadataItem | null>(null);

  useEffect(() => {
    setView({ kind: "list" });
  }, [scope.depId]);

  const filtered = useMemo(() => {
    const term = search.trim().toLowerCase();
    if (!term) return items;
    return items.filter((item) => {
      const summary = copy.summary({ name: item.plugin, displayName: item.displayName });
      return item.plugin.toLowerCase().includes(term)
        || item.displayName.toLowerCase().includes(term)
        || summary.toLowerCase().includes(term);
    });
  }, [items, search, copy]);

  const current = view.kind === "detail"
    ? items.find((item) => item.plugin === view.plugin) ?? null
    : null;
  const currentSchema = useMemo(() => (current ? parseSchema(current.schema) : null), [current]);
  const fields = useMemo(() => schemaProperties(currentSchema), [currentSchema]);

  const remove = useMutation({
    mutationFn: (plugin: string) => pluginMetadataApi.remove(scope.depId!, plugin),
    onSuccess: () => {
      notify("success", t("gateway.pluginMetadata.deleted"));
      setConfirm(null);
      setView({ kind: "list" });
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  function invalidate() {
    queryClient.invalidateQueries({ queryKey: ["gateway-plugin-metadata", scope.depId] });
    queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
  }

  if (!scope.depId) {
    return null;
  }

  return (
    <>
      {view.kind === "detail" && current ? (
        <PluginMetadataDetailView
          current={current}
          schema={currentSchema}
          fields={fields}
          probedAt={probedAt}
          deploymentName={deploymentName}
          deploymentId={scope.depId}
          canWrite={canWrite}
          onBack={() => setView({ kind: "list" })}
          onEdit={() => setEditing(current)}
          onDelete={() => setConfirm(current)}
        />
      ) : loading ? (
        <TableSkeleton label={t("common.loading")} columns={3} rows={4} />
      ) : (
        <PluginMetadataTable
          items={items}
          filtered={filtered}
          search={search}
          onSearch={setSearch}
          loading={false}
          error={error}
          probedAt={probedAt}
          onSelect={(plugin) => setView({ kind: "detail", plugin })}
        />
      )}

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
