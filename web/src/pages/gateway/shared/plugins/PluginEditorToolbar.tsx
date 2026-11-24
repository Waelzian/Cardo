import { useI18n } from "@/i18n/I18nProvider";

export type PluginFilter = "all" | "enabled" | "typed" | "schema";

const FILTERS = [
  { value: "all", label: "gateway.plugins.filterAll" },
  { value: "enabled", label: "gateway.plugins.filterEnabled" },
  { value: "typed", label: "gateway.plugins.filterTyped" },
  { value: "schema", label: "gateway.plugins.filterSchema" },
] as const;

export function PluginEditorToolbar({
  search,
  onSearch,
  filter,
  onFilter,
  count,
}: {
  search: string;
  onSearch: (value: string) => void;
  filter: PluginFilter;
  onFilter: (value: PluginFilter) => void;
  count: number;
}) {
  const { t } = useI18n();

  return (
    <div className="table-toolbar plugin-toolbar">
      <label className="field field-search">
        <span className="sr-only">{t("gateway.plugins.search")}</span>
        <input
          type="search"
          value={search}
          placeholder={t("gateway.plugins.search")}
          onChange={(event) => onSearch(event.target.value)}
        />
      </label>

      <div className="plugin-filters" role="group" aria-label={t("gateway.plugins.modeLabel")}>
        {FILTERS.map((item) => (
          <button
            key={item.value}
            type="button"
            className="plugin-filter"
            aria-pressed={filter === item.value}
            onClick={() => onFilter(item.value)}
          >
            {t(item.label)}
          </button>
        ))}
      </div>

      <span className="toolbar-count tnum">
        {t("gateway.plugins.resultCount", { count })}
      </span>
    </div>
  );
}
