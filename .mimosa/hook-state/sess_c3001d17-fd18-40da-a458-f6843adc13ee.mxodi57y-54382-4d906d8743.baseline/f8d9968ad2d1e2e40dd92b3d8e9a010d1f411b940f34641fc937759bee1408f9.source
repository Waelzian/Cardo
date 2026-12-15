import type { Group } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function UsersToolbar({ search, groupId, groups, total, onSearch, onGroup, onExport }: {
  search: string;
  groupId: string;
  groups: Group[];
  total: number;
  onSearch: (value: string) => void;
  onGroup: (value: string) => void;
  onExport: () => void;
}) {
  const { t } = useI18n();

  return (
    <div className="workspace-toolbar">
      <Input
        type="search"
        value={search}
        placeholder={t("users.searchPlaceholder")}
        aria-label={t("users.searchPlaceholder")}
        onChange={(event) => onSearch(event.target.value)}
      />
      <Select value={groupId} aria-label={t("users.table.groups")} onChange={(event) => onGroup(event.target.value)}>
        <option value="all">{t("users.groupAll")}</option>
        {groups.map((group) => <option key={group.id} value={group.id}>{group.name}</option>)}
      </Select>
      <span className="workspace-toolbar-count">
        {total} {t(total === 1 ? "users.resultsOne" : "users.results")}
      </span>
      <Button size="small" variant="quiet" onClick={onExport} disabled={total === 0}>
        {t("common.download")}
      </Button>
    </div>
  );
}
