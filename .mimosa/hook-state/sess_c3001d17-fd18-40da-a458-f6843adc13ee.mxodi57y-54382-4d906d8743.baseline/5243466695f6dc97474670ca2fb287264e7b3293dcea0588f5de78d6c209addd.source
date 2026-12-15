import { ChevronRight, Plus } from "lucide-react";
import type { Group } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

export function GroupsTable({ rows, loading, error, onRetry, onSelect, onCreate }: {
  rows: Group[];
  loading: boolean;
  error: boolean;
  onRetry: () => void;
  onSelect: (id: string) => void;
  onCreate?: () => void;
}) {
  const { t, lang } = useI18n();

  if (error) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("groups.loadError")}</h2>
        <p>{t("common.loadFailed")}</p>
        <Button size="small" onClick={onRetry}>{t("common.retry")}</Button>
      </div>
    );
  }

  if (loading) {
    return <TableSkeleton label={t("common.loading")} columns={3} rows={4} />;
  }

  if (rows.length === 0) {
    return (
      <EmptyState
        title={t("groups.empty")}
        action={onCreate ? <Button size="small" variant="secondary" onClick={onCreate}>
          <Plus size={16} aria-hidden="true" />{t("groups.create")}
        </Button> : null}
      />
    );
  }

  const columns: ResourceColumn<Group>[] = [
    {
      key: "name",
      label: t("common.name"),
      rowHeader: true,
      cell: (group) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(group.id)}>
            {group.name}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small>{group.description || "—"}</small>
        </div>
      ),
    },
    { key: "members", label: t("groups.memberCount"), cell: (group) => group.memberCount },
    { key: "created", label: t("common.created"), cell: (group) => formatDateTime(group.createdAt, lang) },
  ];

  return <ResourceTable caption={t("groups.title")} rows={rows} columns={columns} rowKey={(group) => group.id} />;
}
