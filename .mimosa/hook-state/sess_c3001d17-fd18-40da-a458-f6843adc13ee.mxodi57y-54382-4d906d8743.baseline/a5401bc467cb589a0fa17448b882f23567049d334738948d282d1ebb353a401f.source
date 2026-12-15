import { ChevronRight } from "lucide-react";
import type { ReleaseSummary } from "@/shared/api/types";
import { Pagination } from "@/shared/components/layout/Pagination";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { GatewayStatusBadge } from "../shared/GatewayBadges";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { RELEASES_PAGE_SIZE } from "./useReleases";

type Props = {
  rows: ReleaseSummary[];
  total: number;
  page: number;
  loading: boolean;
  error: unknown;
  onPage: (page: number) => void;
  onSelect: (id: string) => void;
  onReload: () => void;
};

/** 发布记录：按发起时间倒序分页，点击行进入详情。 */
export function ReleasesHistory({
  rows,
  total,
  page,
  loading,
  error,
  onPage,
  onSelect,
  onReload,
}: Props) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  if (error && rows.length === 0) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("gateway.releases.loadError")}</h2>
        <p>{t("common.loadFailed")}</p>
        <Button size="small" onClick={onReload}>{t("common.retry")}</Button>
      </div>
    );
  }

  if (loading && rows.length === 0) {
    return <TableSkeleton label={t("common.loading")} columns={6} rows={5} />;
  }

  if (rows.length === 0) {
    return (
      <EmptyState
        title={t("gateway.releases.history.empty")}
        description={t("gateway.releases.history.emptyHint")}
      />
    );
  }

  const columns: ResourceColumn<ReleaseSummary>[] = [
    {
      key: "version",
      label: t("gateway.releases.history.table.version"),
      rowHeader: true,
      cell: (release) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onSelect(release.id)}>
            {release.version !== null ? `#${release.version}` : release.id.slice(0, 8)}
            <ChevronRight size={16} aria-hidden="true" />
          </button>
          {release.retryOf ? <small className="mono">{release.retryOf.slice(0, 8)}</small> : null}
        </div>
      ),
    },
    {
      key: "status",
      label: t("gateway.releases.history.table.status"),
      cell: (release) => {
        const status = labels.release(release.status);
        return <GatewayStatusBadge status={status.status}>{status.label}</GatewayStatusBadge>;
      },
    },
    {
      key: "source",
      label: t("gateway.releases.history.table.source"),
      cell: (release) => labels.releaseSource(release.source),
    },
    {
      key: "changes",
      label: t("gateway.releases.history.table.changes"),
      cell: (release) => release.changeCount,
    },
    {
      key: "created",
      label: t("gateway.releases.history.table.created"),
      cell: (release) => formatDateTime(release.createdAt, lang),
    },
    {
      key: "completed",
      label: t("gateway.releases.history.table.completed"),
      cell: (release) => formatDateTime(release.completedAt, lang),
    },
    {
      key: "initiator",
      label: t("gateway.releases.detail.initiator"),
      cell: (release) => release.createdByName ?? "—",
    },
  ];

  return (
    <>
      <ResourceTable
        caption={t("gateway.releases.tab.history")}
        rows={rows}
        columns={columns}
        rowKey={(release) => release.id}
      />
      {total > RELEASES_PAGE_SIZE ? (
        <div className="workspace-list-foot">
          <Pagination page={page} pageSize={RELEASES_PAGE_SIZE} total={total} onPage={onPage} />
        </div>
      ) : null}
    </>
  );
}
