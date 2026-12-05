import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { serversApi } from "@/panel/api";
import type { ServerTaskSummary } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { CommandStatusBadge } from "./ServerBits";
import { actionKey } from "./serverFormat";

export function ServerTasksPage() {
  const { t, lang } = useI18n();
  const navigate = useNavigate();
  const [cursor, setCursor] = useState<string | undefined>(undefined);

  const tasks = useQuery({
    queryKey: ["server-tasks", cursor ?? "first"],
    queryFn: () => serversApi.tasks(50, cursor),
    refetchInterval: 10_000,
  });

  const items = tasks.data?.items ?? [];
  const columns: ResourceColumn<ServerTaskSummary>[] = [
    { key: "time", label: t("servers.tasks.createdAt"), rowHeader: true,
      cell: (row) => formatDateTime(row.createdAt, lang) },
    { key: "action", label: t("servers.ops.action"), cell: (row) => t(actionKey(row.action)) },
    { key: "target", label: t("servers.ops.target"), cell: (row) => <span className="servers-mono">{row.target}</span> },
    { key: "scope", label: t("servers.tasks.scope"), cell: (row) => describeScope(row, t) },
    { key: "status", label: t("servers.ops.status"), cell: (row) => <CommandStatusBadge status={row.status} /> },
    { key: "result", label: t("servers.tasks.result"),
      cell: (row) => `${row.succeeded}/${row.total} · ${t("servers.tasks.failedCount", { count: row.failed + row.rejected })}` },
    { key: "requester", label: t("servers.ops.requestedBy"), cell: (row) => row.requestedByName ?? "—" },
    { key: "actions", label: t("servers.actions"),
      cell: (row) => (
        <Button size="small" variant="quiet" onClick={() => navigate(`/nodes/tasks/${row.id}`)}>
          {t("servers.tasks.open")}
        </Button>
      ) },
  ];

  return (
    <div className="workspace-page servers-workspace">
      <WorkspaceHeading
        title={t("servers.tasks.title")}
        description={t("servers.tasks.subtitle")}
        actions={
          <Button variant="quiet" onClick={() => navigate("/nodes")}>
            {t("servers.tasks.back")}
          </Button>
        }
      />

      <div className="workspace-toolbar">
        <span className="workspace-toolbar-count">{t("servers.tasks.count", { count: items.length })}</span>
        {cursor ? (
          <Button size="small" variant="quiet" onClick={() => setCursor(undefined)}>
            {t("servers.tasks.latest")}
          </Button>
        ) : null}
        {tasks.data?.nextCursor ? (
          <Button size="small" variant="quiet" onClick={() => setCursor(tasks.data?.nextCursor ?? undefined)}>
            {t("servers.tasks.more")}
          </Button>
        ) : null}
      </div>

      <section aria-busy={tasks.isFetching}>
        {tasks.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={7} />
        ) : tasks.isError && !tasks.data ? (
          <div className="f-load-error" role="alert">
            <h2>{t("common.loadFailed")}</h2>
            <Button size="small" onClick={() => { void tasks.refetch(); }}>{t("common.retry")}</Button>
          </div>
        ) : items.length === 0 ? (
          <EmptyState title={t("servers.tasks.empty")} description={t("servers.tasks.emptyHint")} />
        ) : (
          <ResourceTable
            caption={t("servers.tasks.title")}
            rows={items}
            columns={columns}
            rowKey={(row) => row.id}
          />
        )}
      </section>
    </div>
  );
}

function describeScope(row: ServerTaskSummary, t: ReturnType<typeof useI18n>["t"]): string {
  switch (row.targetMode) {
    case "tag":
      return t("servers.tasks.scopeTag", { tag: row.targetDetail });
    case "environment":
      return t("servers.tasks.scopeEnvironment");
    default:
      return t("servers.tasks.scopeServers", { count: row.total });
  }
}
