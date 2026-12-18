import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";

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
      <Button
        size="small"
        variant={!onlyIssues ? "primary" : "quiet"}
        onClick={() => onOnlyIssues(false)}
      >
        {t("overview.topology.filterAll")}
      </Button>
      <Button
        size="small"
        variant={onlyIssues ? "primary" : "quiet"}
        onClick={() => onOnlyIssues(true)}
      >
        {t("overview.topology.filterIssues")}
      </Button>
      <input
        className="overview-topology__search"
        type="search"
        value={search}
        onChange={(event) => onSearch(event.target.value)}
        placeholder={t("overview.topology.searchPlaceholder")}
        aria-label={t("overview.topology.searchPlaceholder")}
      />
    </div>
  );
}
