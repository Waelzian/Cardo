import { ChevronRight, Plus } from "lucide-react";
import type { UserSummary } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { UserStatusBadge } from "../shared/IdentityStatus";

export function UsersTable({ rows, selectedId, onSelect, onCreate, loading, error, onRetry }: {
  rows: UserSummary[];
  selectedId: string | null;
  onSelect: (id: string) => void;
  onCreate?: () => void;
  loading: boolean;
  error: boolean;
  onRetry: () => void;
}) {
  const { t, lang } = useI18n();

  if (error) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("users.loadError")}</h2>
        <p>{t("common.loadFailed")}</p>
        <Button size="small" onClick={onRetry}>{t("common.retry")}</Button>
      </div>
    );
  }

  if (loading && rows.length === 0) {
    return <TableSkeleton label={t("common.loading")} columns={6} rows={5} />;
  }

  if (rows.length === 0) {
    return (
      <EmptyState
        title={t("users.empty")}
        description={t("users.emptyHint")}
        action={onCreate ? <Button size="small" variant="secondary" onClick={onCreate}>
          <Plus size={16} aria-hidden="true" />{t("users.invite")}
        </Button> : null}
      />
    );
  }

  const columns: ResourceColumn<UserSummary>[] = [
    {
      key: "user",
      label: t("users.table.user"),
      rowHeader: true,
      cell: (user) => (
        <div className="workspace-record">
          <button
            type="button"
            className="workspace-record-link"
            aria-current={user.id === selectedId ? "true" : undefined}
            onClick={() => onSelect(user.id)}
          >
            {user.displayName}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small>{user.userName}{user.email ? ` · ${user.email}` : ""}</small>
        </div>
      ),
    },
    { key: "status", label: t("users.table.status"), cell: (user) => <UserStatusBadge status={user.status} /> },
    {
      key: "roles",
      label: t("users.table.roles"),
      cell: (user) => user.roles.length === 0
        ? <span className="f-muted">—</span>
        : <div className="workspace-tags">{user.roles.map((role) => <StatusBadge key={role.id}>{role.name}</StatusBadge>)}</div>,
    },
    {
      key: "groups",
      label: t("users.table.groups"),
      cell: (user) => user.groups.join(", ") || <span className="f-muted">—</span>,
    },
    {
      key: "mfa",
      label: t("users.table.mfa"),
      cell: (user) => user.hasTotp ? "TOTP" : user.passkeyCount > 0 ? "Passkey" : <span className="f-muted">—</span>,
    },
    { key: "lastSeen", label: t("users.table.lastSeen"), cell: (user) => formatDateTime(user.lastLoginAt, lang) },
  ];

  return <ResourceTable caption={t("users.title")} rows={rows} columns={columns} rowKey={(user) => user.id} />;
}
