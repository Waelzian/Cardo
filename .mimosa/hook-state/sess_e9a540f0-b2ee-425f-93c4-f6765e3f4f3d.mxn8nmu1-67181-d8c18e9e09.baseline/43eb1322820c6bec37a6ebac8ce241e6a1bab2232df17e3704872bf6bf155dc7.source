import { ChevronRight, Plus } from "lucide-react";
import type { Role } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function RolesTable({ rows, loading, error, onRetry, onSelect, onCreate }: {
  rows: Role[];
  loading: boolean;
  error: boolean;
  onRetry: () => void;
  onSelect: (id: string) => void;
  onCreate?: () => void;
}) {
  const { t } = useI18n();

  if (error) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("roles.loadError")}</h2>
        <p>{t("common.loadFailed")}</p>
        <Button size="small" onClick={onRetry}>{t("common.retry")}</Button>
      </div>
    );
  }

  if (loading) {
    return <TableSkeleton label={t("common.loading")} columns={5} rows={4} />;
  }

  if (rows.length === 0) {
    return (
      <EmptyState
        title={t("roles.empty")}
        action={onCreate ? <Button size="small" variant="secondary" onClick={onCreate}>
          <Plus size={16} aria-hidden="true" />{t("roles.create")}
        </Button> : null}
      />
    );
  }

  const columns: ResourceColumn<Role>[] = [
    {
      key: "name",
      label: t("common.name"),
      rowHeader: true,
      cell: (role) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(role.id)}>
            {role.name}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small>{role.description || "—"}</small>
        </div>
      ),
    },
    {
      key: "builtin",
      label: t("common.status"),
      cell: (role) => role.isBuiltin ? <StatusBadge>{t("roles.builtin")}</StatusBadge> : <span className="f-muted">—</span>,
    },
    { key: "permissions", label: t("common.permissions"), cell: (role) => role.permissions.length },
    { key: "users", label: t("roles.userCount"), cell: (role) => role.userCount },
    { key: "groups", label: t("roles.groupCount"), cell: (role) => role.groupCount },
  ];

  return <ResourceTable caption={t("roles.title")} rows={rows} columns={columns} rowKey={(role) => role.id} />;
}
