import { useQuery } from "@tanstack/react-query";
import { ChevronRight } from "lucide-react";
import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { appsApi } from "@/panel/api";
import type { AppDeploymentSummary } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Select } from "@/shared/components/ui/FormControls";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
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
        <div className="identity-record">
          <button type="button" className="identity-record-link" onClick={() => navigate(`/apps/deployments/${row.id}`)}>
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

  return (
    <div className="identity-workspace apps-workspace">
      <header className="f-workspace-heading">
        <div>
          <h1>{t("apps.deployments.title")}</h1>
          <p>{t("apps.deployments.subtitle")}</p>
        </div>
      </header>

      <div className="identity-toolbar apps-toolbar">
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
        <span className="identity-toolbar-count">{list.data?.total ?? 0}</span>
      </div>

      {(list.data?.items.length ?? 0) === 0 && !list.isLoading ? (
        <EmptyState title={t("apps.deployments.empty")} description={t("apps.deployments.emptyHint")} />
      ) : (
        <ResourceTable
          caption={t("apps.deployments.title")}
          rows={list.data?.items ?? []}
          columns={columns}
          rowKey={(row) => row.id}
        />
      )}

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
