import { Plus, RefreshCw } from "lucide-react";
import type {
  GatewayRegistryEntry,
  GatewayRegistrySummary,
} from "@/shared/api/types";
import { Pagination } from "@/shared/components/layout/Pagination";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Summary } from "@/shared/components/layout/Summary";
import { Button } from "@/shared/components/ui/Button";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { RegistryTable } from "./RegistryTable";

export function RegistryListView({
  summary,
  rows,
  total,
  loading,
  error,
  refreshing,
  search,
  kind,
  health,
  page,
  pageSize,
  onSearch,
  onKind,
  onHealth,
  onRefresh,
  onRetry,
  onSelect,
  onPage,
  canWrite,
  onCreate,
}: {
  summary: GatewayRegistrySummary;
  rows: GatewayRegistryEntry[];
  total: number;
  loading: boolean;
  error: boolean;
  refreshing: boolean;
  search: string;
  kind: string;
  health: string;
  page: number;
  pageSize: number;
  onSearch: (value: string) => void;
  onKind: (value: string) => void;
  onHealth: (value: string) => void;
  onRefresh: () => void;
  onRetry: () => void;
  onSelect: (id: string) => void;
  onPage: (page: number) => void;
  canWrite: boolean;
  onCreate: () => void;
}) {
  const { t } = useI18n();
  const summaryItems = [
    { label: t("gateway.registry.summary.total"), value: summary.total },
    { label: t("gateway.registry.summary.managed"), value: summary.managed },
    { label: t("gateway.registry.summary.external"), value: summary.external },
    { label: t("gateway.registry.summary.attention"), value: summary.attention },
  ];

  return (
    <>
      <WorkspaceHeading
        title={t("gateway.registry.title")}
        description={t("gateway.registry.subtitle")}
        actions={
          <>
            <Button variant="quiet" onClick={onRefresh} busy={refreshing}>
              <RefreshCw size={17} aria-hidden="true" />{t("gateway.registry.refresh")}
            </Button>
            {canWrite ? (
              <Button variant="primary" onClick={onCreate}>
                <Plus size={17} aria-hidden="true" />{t("gateway.registry.create")}
              </Button>
            ) : null}
          </>
        }
      />
      <Summary items={summaryItems} name="gateway-registry" />

      <div className="workspace-toolbar registry-toolbar">
        <Input type="search" value={search} placeholder={t("gateway.registry.searchPlaceholder")}
          aria-label={t("gateway.registry.searchPlaceholder")}
          onChange={(event) => onSearch(event.target.value)} />
        <Select value={kind} aria-label={t("gateway.registry.filter.kind")}
          onChange={(event) => onKind(event.target.value)}>
          <option value="">{t("gateway.registry.filter.allKinds")}</option>
          <option value="managed">{t("gateway.registry.kind.managed")}</option>
          <option value="external">{t("gateway.registry.kind.external")}</option>
        </Select>
        <Select value={health} aria-label={t("gateway.registry.filter.health")}
          onChange={(event) => onHealth(event.target.value)}>
          <option value="">{t("gateway.registry.filter.allHealth")}</option>
          <option value="healthy">{t("gateway.environments.health.healthy")}</option>
          <option value="unreachable">{t("gateway.environments.health.unreachable")}</option>
          <option value="unauthorized">{t("gateway.environments.health.unauthorized")}</option>
          <option value="unknown">{t("gateway.environments.health.unknown")}</option>
        </Select>
        <span className="workspace-toolbar-count">{t("gateway.registry.count", { total })}</span>
      </div>

      {error && rows.length === 0 ? (
        <div className="f-load-error" role="alert">
          <h2>{t("gateway.registry.loadError")}</h2>
          <p>{t("common.loadFailed")}</p>
          <Button size="small" onClick={onRetry}>{t("common.retry")}</Button>
        </div>
      ) : loading ? (
        <TableSkeleton label={t("common.loading")} columns={7} rows={5} />
      ) : (
        <RegistryTable rows={rows} onSelect={onSelect} />
      )}

      <div className="workspace-list-foot">
        <Pagination page={page} pageSize={pageSize} total={total} onPage={onPage} />
      </div>
    </>
  );
}
