import type { PluginMetadataItem } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { errorMessage } from "@/api";
import { usePluginCopy } from "../shared/plugins/usePluginCopy";

/** 元数据索引：已探测插件、配置状态与更新时间。 */
export function PluginMetadataTable({
  items,
  filtered,
  search,
  onSearch,
  loading,
  error,
  probedAt,
  selected,
  onSelect,
  canWrite,
  onEdit,
}: {
  items: PluginMetadataItem[];
  filtered: PluginMetadataItem[];
  search: string;
  onSearch: (value: string) => void;
  loading: boolean;
  error: unknown;
  probedAt: string | null;
  selected: string | null;
  onSelect: (plugin: string) => void;
  canWrite: boolean;
  onEdit: (item: PluginMetadataItem) => void;
}) {
  const { t, lang } = useI18n();
  const copy = usePluginCopy();
  const configured = items.filter((item) => item.values !== null).length;

  return (
    <section className="list-card" aria-label={t("gateway.pluginMetadata.listLabel")}>
      <div className="table-toolbar">
        <label className="field field-search">
          <span className="sr-only">{t("gateway.pluginMetadata.search")}</span>
          <input
            type="search"
            value={search}
            onChange={(event) => onSearch(event.target.value)}
            placeholder={t("gateway.pluginMetadata.search")}
          />
        </label>
        <span className="toolbar-count tnum">
          {filtered.length} / {items.length}
        </span>
      </div>

      {loading ? (
        <div className="loading-block">
          <span className="spinner" aria-hidden="true" />
          {t("common.loading")}
        </div>
      ) : error ? (
        <p className="hint">{errorMessage(error)}</p>
      ) : !probedAt ? (
        <div style={{ padding: "18px 12px" }}>
          <p className="cell-strong">{t("gateway.pluginMetadata.noProbe")}</p>
          <p className="hint">{t("gateway.pluginMetadata.noProbeHint")}</p>
        </div>
      ) : items.length === 0 ? (
        <p className="hint" style={{ padding: "18px 12px" }}>
          {t("gateway.pluginMetadata.empty")}
        </p>
      ) : filtered.length === 0 ? (
        <p className="hint" style={{ padding: "18px 12px" }}>
          {t("gateway.pluginMetadata.noMatch")}
        </p>
      ) : (
        <div className="table-scroll">
          <table className="data-table">
            <thead>
              <tr>
                <th>{t("gateway.pluginMetadata.colPlugin")}</th>
                <th>{t("gateway.pluginMetadata.colUsage")}</th>
                <th>{t("gateway.pluginMetadata.colStatus")}</th>
                <th>{t("gateway.pluginMetadata.colUpdated")}</th>
                <th aria-label={t("gateway.pluginMetadata.edit")} />
              </tr>
            </thead>
            <tbody>
              {filtered.map((item) => {
                const configuredItem = item.values !== null;
                return (
                  <tr
                    key={item.plugin}
                    className={
                      `is-clickable${item.plugin === selected ? " is-selected" : ""}`
                    }
                    onClick={() => onSelect(item.plugin)}
                  >
                    <td>
                      <span className="cell-primary">
                        <span className="cell-strong">
                          {copy.title({ name: item.plugin, displayName: item.displayName })}
                        </span>
                        <code className="plugin-code">{item.plugin}</code>
                      </span>
                    </td>
                    <td>
                      {copy.summary({ name: item.plugin, displayName: item.displayName })
                        || "—"}
                    </td>
                    <td>
                      <StatusMark
                        status={configuredItem ? "active" : "pending"}
                        label={
                          configuredItem
                            ? t("gateway.pluginMetadata.configured")
                            : t("gateway.pluginMetadata.notConfigured")
                        }
                      />
                    </td>
                    <td className="tnum">
                      {item.updatedAt ? formatDateTime(item.updatedAt, lang) : "—"}
                    </td>
                    <td>
                      <button
                        type="button"
                        className="btn btn-ghost btn-small"
                        disabled={!canWrite}
                        onClick={(event) => {
                          event.stopPropagation();
                          onEdit(item);
                        }}
                      >
                        {t("gateway.pluginMetadata.edit")}
                      </button>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      <footer className="list-foot">
        <span>{t("gateway.pluginMetadata.publishHint")}</span>
        <span className="tnum">
          {t("gateway.pluginMetadata.summaryConfigured")} {configured} / {items.length}
        </span>
      </footer>
    </section>
  );
}
