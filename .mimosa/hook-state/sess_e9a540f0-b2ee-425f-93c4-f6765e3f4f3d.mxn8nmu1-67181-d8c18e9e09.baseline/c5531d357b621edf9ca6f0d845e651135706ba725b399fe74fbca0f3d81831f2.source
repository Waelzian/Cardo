import { ChevronRight } from "lucide-react";
import type { PluginMetadataItem } from "@/shared/api/types";
import { errorMessage } from "@/panel/api";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { usePluginCopy } from "../shared/plugins/usePluginCopy";

/** 元数据索引：已探测插件、配置状态与更新时间。 */
export function PluginMetadataTable({ items, filtered, search, onSearch, loading, error, probedAt, onSelect }: {
  items: PluginMetadataItem[];
  filtered: PluginMetadataItem[];
  search: string;
  onSearch: (value: string) => void;
  loading: boolean;
  error: unknown;
  probedAt: string | null;
  onSelect: (plugin: string) => void;
}) {
  const { t, lang } = useI18n();
  const copy = usePluginCopy();
  const configured = items.filter((item) => item.values !== null).length;

  if (loading) {
    return <TableSkeleton label={t("common.loading")} columns={4} rows={5} />;
  }

  if (error) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("gateway.pluginMetadata.tab")}</h2>
        <p>{errorMessage(error)}</p>
      </div>
    );
  }

  if (!probedAt) {
    return <EmptyState title={t("gateway.pluginMetadata.noProbe")} description={t("gateway.pluginMetadata.noProbeHint")} />;
  }

  if (items.length === 0) {
    return <EmptyState title={t("gateway.pluginMetadata.empty")} />;
  }

  const columns: ResourceColumn<PluginMetadataItem>[] = [
    {
      key: "plugin",
      label: t("gateway.pluginMetadata.colPlugin"),
      rowHeader: true,
      cell: (item) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(item.plugin)}>
            {copy.title({ name: item.plugin, displayName: item.displayName })}
            <ChevronRight size={16} aria-hidden="true" />
          </button>
          <small className="mono">{item.plugin}</small>
        </div>
      ),
    },
    {
      key: "usage",
      label: t("gateway.pluginMetadata.colUsage"),
      cell: (item) => copy.summary({ name: item.plugin, displayName: item.displayName }) || "—",
    },
    {
      key: "status",
      label: t("gateway.pluginMetadata.colStatus"),
      cell: (item) => <StatusBadge tone={item.values !== null ? "success" : "warning"}>
        {item.values !== null
          ? t("gateway.pluginMetadata.configured")
          : t("gateway.pluginMetadata.notConfigured")}
      </StatusBadge>,
    },
    {
      key: "updated",
      label: t("gateway.pluginMetadata.colUpdated"),
      cell: (item) => item.updatedAt ? formatDateTime(item.updatedAt, lang) : "—",
    },
  ];

  return (
    <>
      <div className="workspace-toolbar">
        <Input type="search" value={search} placeholder={t("gateway.pluginMetadata.search")}
          aria-label={t("gateway.pluginMetadata.search")}
          onChange={(event) => onSearch(event.target.value)} />
        <span className="workspace-toolbar-count">{filtered.length} / {items.length}</span>
        <span className="f-muted">{t("gateway.pluginMetadata.summaryConfigured")} {configured}</span>
      </div>
      {filtered.length === 0 ? (
        <EmptyState title={t("gateway.pluginMetadata.noMatch")} />
      ) : (
        <ResourceTable caption={t("gateway.pluginMetadata.listLabel")} rows={filtered}
          columns={columns} rowKey={(item) => item.plugin} />
      )}
    </>
  );
}
