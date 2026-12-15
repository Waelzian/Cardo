import type { Dispatch, SetStateAction } from "react";
import { useNavigate } from "react-router-dom";
import type { Server } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function ServersToolbar({
  search,
  onSearch,
  tag,
  onTag,
  tags,
  canBatch,
  selected,
  setSelected,
  rows,
  onOpenBatch,
}: {
  search: string;
  onSearch: (value: string) => void;
  tag: string;
  onTag: (value: string) => void;
  tags: string[];
  canBatch: boolean;
  selected: Set<string>;
  setSelected: Dispatch<SetStateAction<Set<string>>>;
  rows: Server[];
  onOpenBatch: () => void;
}) {
  const { t } = useI18n();
  const navigate = useNavigate();

  return (
    <div className="workspace-toolbar">
      <Input
        type="search"
        value={search}
        placeholder={t("servers.search")}
        aria-label={t("servers.search")}
        onChange={(event) => onSearch(event.target.value)}
      />
      <Select
        value={tag}
        aria-label={t("servers.batch.tagFilter")}
        onChange={(event) => onTag(event.target.value)}
      >
        <option value="">{t("servers.batch.allTags")}</option>
        {tags.map((value) => <option key={value} value={value}>{value}</option>)}
      </Select>
      {canBatch ? (
        <label className="f-check-option">
          <Checkbox
            checked={rows.length > 0 && rows.every((server) => selected.has(server.id))}
            onChange={(event) => {
              setSelected((current) => {
                const next = new Set(current);
                for (const server of rows) {
                  if (event.target.checked) {
                    next.add(server.id);
                  } else {
                    next.delete(server.id);
                  }
                }

                return next;
              });
            }}
          />
          <span>{t("servers.batch.selectAll")}</span>
        </label>
      ) : null}
      <span className="workspace-toolbar-count">
        {t("servers.batch.selectedCount", { count: selected.size })} · {rows.length} {t("servers.searchCount")}
      </span>
      <Button size="small" variant="quiet" onClick={() => navigate("/nodes/tasks")}>
        {t("servers.batch.tasks")}
      </Button>
      <Button size="small" variant="quiet" onClick={() => navigate("/nodes/alerts")}>
        {t("alert.title")}
      </Button>
      <Button size="small" variant="quiet" onClick={() => navigate("/nodes/agent-updates")}>
        {t("servers.updates.title")}
      </Button>
      {canBatch ? (
        <Button
          size="small"
          variant="primary"
          disabled={selected.size === 0 && !tag}
          onClick={onOpenBatch}
        >
          {t("servers.batch.open")}
        </Button>
      ) : null}
    </div>
  );
}
