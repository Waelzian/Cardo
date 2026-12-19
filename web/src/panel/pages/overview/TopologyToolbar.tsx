import { Search } from "lucide-react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { FilterChips } from "@/shared/components/ui/FilterChips";
import { Input } from "@/shared/components/ui/FormControls";

const LEGEND: { tone: string; key: "overview.topology.legendHealthy" | "overview.topology.legendWarning" | "overview.topology.legendCritical" | "overview.topology.legendIdle" }[] = [
  { tone: "ok", key: "overview.topology.legendHealthy" },
  { tone: "warn", key: "overview.topology.legendWarning" },
  { tone: "danger", key: "overview.topology.legendCritical" },
  { tone: "idle", key: "overview.topology.legendIdle" },
];

export function TopologyToolbar({
  search,
  onSearch,
  onlyIssues,
  onOnlyIssues,
}: {
  search: string;
  onSearch: (value: string) => void;
  onlyIssues: boolean;
  onOnlyIssues: (value: boolean) => void;
}) {
  const { t } = useI18n();

  return (
    <div className="overview-topology__toolbar">
      <FilterChips
        ariaLabel={t("overview.topology.title")}
        value={onlyIssues ? "issues" : "all"}
        onChange={(value) => onOnlyIssues(value === "issues")}
        items={[
          { value: "all", label: t("overview.topology.filterAll") },
          { value: "issues", label: t("overview.topology.filterIssues") },
        ]}
      />
      <div className="overview-topology__search">
        <Search size={14} aria-hidden="true" />
        <Input
          type="search"
          value={search}
          onChange={(event) => onSearch(event.target.value)}
          placeholder={t("overview.topology.searchPlaceholder")}
          aria-label={t("overview.topology.searchPlaceholder")}
        />
      </div>
      <div className="overview-topology__legend" role="list" aria-label={t("overview.topology.legend")}>
        {LEGEND.map((item) => (
          <span key={item.tone} role="listitem" data-tone={item.tone}>
            <i aria-hidden="true" />{t(item.key)}
          </span>
        ))}
      </div>
    </div>
  );
}
