import { useQuery } from "@tanstack/react-query";
import { ChevronRight } from "lucide-react";
import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { appsApi } from "@/panel/api";
import type { AppDeploymentSummary } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Select } from "@/shared/components/ui/FormControls";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { useAppLabels } from "./appsFormat";
import "../identity/shared/IdentityWorkspace.css";
import "./AppStoreWorkspace.css";

const PAGE_SIZE = 25;

export function AppDeploymentsPage() {
  const { t, lang } = useI18n();
  const labels = useAppLabels();
  const navigate = useNavigate();
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState("");
  const [page, setPage] = useState(1);
  const debounced = useDebouncedValue(search.trim(), 250);

  const list = useQuery({
    queryKey: ["app-deployments", status, debounced, page],
    queryFn: () => appsApi.deployments.list({
      status: status || undefined,
      search: debounced || undefined,
      page,
      pageSize: PAGE_SIZE,
    }),
    staleTime: 10_000,
  });

  const columns: ResourceColumn<AppDeploymentSummary>[] = [
    {
      key: "name",
      label: t("apps.deployments.table.name"),
      rowHeader: true,
      cell: (row) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => navigate(`/deployments/${row.id}`)}>
            {row.name}
            <ChevronRight size={16} aria-hidden="true" />
          </button>
          <small>{row.nodeName} · {row.ports.map((port) => `:${port.hostPort}`).join(" ") || "—"}</small>
        </div>
      ),
    },
    {
      key: "package",
      label: t("apps.deployments.table.package"),
      cell: (row) => <span>{row.packageName} <span className="mono">{row.packageVersion}</span></span>,
    },
    {
      key: "status",
      label: t("apps.deployments.table.status"),
      cell: (row) => <StatusBadge tone={labels.statusTone(row.status)}>{labels.status(row.status)}</StatusBadge>,
    },
    {
      key: "health",
      label: t("apps.deployments.table.health"),
      cell: (row) => <StatusBadge tone={labels.healthTone(row.health)}>{labels.health(row.health)}</StatusBadge>,
    },
    {
      key: "revision",
      label: t("apps.deployments.table.revision"),
      cell: (row) => (
        <span className="mono">
          {row.appliedRevisionNumber ?? "—"} / {row.targetRevisionNumber ?? "—"}
        </span>
      ),
    },
    {
      key: "updated",
      label: t("apps.deployments.table.updated"),
      cell: (row) => <span className="mono">{formatDateTime(row.updatedAt, lang)}</span>,
    },
  ];

  const items = list.data?.items ?? [];
  const body = list.isLoading ? (
    <TableSkeleton label={t("common.loading")} columns={6} />
  ) : list.isError && !list.data ? (
    <div className="f-load-error" role="alert">
      <h2>{t("common.loadFailed")}</h2>
      <Button size="small" onClick={() => { void list.refetch(); }}>{t("common.retry")}</Button>
    </div>
  ) : items.length === 0 ? (
    <EmptyState title={t("apps.deployments.empty")} description={t("apps.deployments.emptyHint")} />
  ) : (
    <ResourceTable
      caption={t("apps.deployments.title")}
      rows={items}
      columns={columns}
      rowKey={(row) => row.id}
    />
  );

  return (
    <div className="workspace-page apps-workspace">
      <header className="f-workspace-heading">
        <div>
          <h1>{t("apps.deployments.title")}</h1>
          <p>{t("apps.deployments.subtitle")}</p>
        </div>
      </header>

      <div className="workspace-toolbar apps-toolbar">
        <input
          className="f-control"
          type="search"
          value={search}
          placeholder={t("apps.deployments.search")}
          aria-label={t("apps.deployments.search")}
          onChange={(event) => { setSearch(event.target.value); setPage(1); }}
        />
        <Select
          value={status}
          aria-label={t("apps.deployments.table.status")}
          onChange={(event) => { setStatus(event.target.value); setPage(1); }}
        >
          <option value="">{t("apps.filter.all")}</option>
          {["pending_approval", "deploying", "running", "stopped", "failed", "removing"].map((value) => (
            <option key={value} value={value}>{labels.status(value)}</option>
          ))}
        </Select>
        <span className="workspace-toolbar-count">{list.data?.total ?? 0}</span>
      </div>

      {body}

      {list.data && list.data.total > PAGE_SIZE && (
        <nav className="f-pagination" aria-label={t("apps.deployments.title")}>
          <button className="f-button f-button--quiet" type="button" disabled={page <= 1} onClick={() => setPage((value) => value - 1)}>‹</button>
          <span className="mono">{page} / {Math.max(1, Math.ceil(list.data.total / PAGE_SIZE))}</span>
          <button className="f-button f-button--quiet" type="button"
            disabled={page >= Math.ceil(list.data.total / PAGE_SIZE)}
            onClick={() => setPage((value) => value + 1)}>›</button>
        </nav>
      )}
    </div>
  );
}
