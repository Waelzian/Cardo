import { ChevronRight, Plus } from "lucide-react";
import type { ClientSummary, OidcClientType } from "@/shared/api/types";
import type { ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { ResourceTable } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

const TYPES: OidcClientType[] = ["web", "spa", "native", "device", "service"];

export function ClientsTable({ rows, loading, error, onRetry, onSelect, onCreate }: {
  rows: ClientSummary[];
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
        <h2>{t("clients.loadError")}</h2>
        <p>{t("common.loadFailed")}</p>
        <Button size="small" onClick={onRetry}>{t("common.retry")}</Button>
      </div>
    );
  }

  if (loading && rows.length === 0) {
    return <TableSkeleton label={t("common.loading")} columns={5} rows={5} />;
  }

  if (rows.length === 0) {
    return (
      <EmptyState
        title={t("clients.empty")}
        action={onCreate ? <Button size="small" variant="secondary" onClick={onCreate}>
          <Plus size={16} aria-hidden="true" />{t("clients.create")}
        </Button> : null}
      />
    );
  }

  const columns: ResourceColumn<ClientSummary>[] = [
    {
      key: "clientId",
      label: t("clients.clientId"),
      rowHeader: true,
      cell: (client) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(client.id)}>
            {client.displayName}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small className="mono">{client.clientId}</small>
        </div>
      ),
    },
    { key: "type", label: t("clients.type"), cell: (client) => client.type },
    {
      key: "status",
      label: t("common.status"),
      cell: (client) => (
        <span className="workspace-tags">
          <StatusBadge tone={client.enabled ? "success" : "neutral"}>
            {client.enabled ? t("common.enabled") : t("common.disabled")}
          </StatusBadge>
          {client.isSystem ? <StatusBadge tone="info">{t("clients.systemClient")}</StatusBadge> : null}
        </span>
      ),
    },
    {
      key: "consent",
      label: t("clients.consentMode"),
      cell: (client) => client.consentMode === "preauthorized"
        ? t("clients.consentPreauthorized")
        : t("clients.consentUser"),
    },
    { key: "updated", label: t("common.updated"), cell: (client) => formatDateTime(client.updatedAt, lang) },
  ];

  return <ResourceTable caption={t("clients.title")} rows={rows} columns={columns} rowKey={(client) => client.id} />;
}

export function ClientsToolbar({ search, type, enabled, total, onSearch, onType, onEnabled }: {
  search: string;
  type: string;
  enabled: string;
  total: number;
  onSearch: (value: string) => void;
  onType: (value: string) => void;
  onEnabled: (value: string) => void;
}) {
  const { t } = useI18n();

  return (
    <div className="workspace-toolbar">
      <Input
        type="search"
        value={search}
        placeholder={t("clients.searchPlaceholder")}
        aria-label={t("clients.searchPlaceholder")}
        onChange={(event) => onSearch(event.target.value)}
      />
      <Select value={type} aria-label={t("clients.type")} onChange={(event) => onType(event.target.value)}>
        <option value="all">{t("clients.typeAll")}</option>
        {TYPES.map((value) => <option key={value} value={value}>{value}</option>)}
      </Select>
      <Select value={enabled} aria-label={t("common.status")} onChange={(event) => onEnabled(event.target.value)}>
        <option value="all">{t("clients.enabledAll")}</option>
        <option value="true">{t("common.enabled")}</option>
        <option value="false">{t("common.disabled")}</option>
      </Select>
      <span className="workspace-toolbar-count">{total} {t("common.rows")}</span>
    </div>
  );
}
