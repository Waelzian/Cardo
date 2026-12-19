import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { RefreshCw, ShieldAlert } from "lucide-react";
import { useState } from "react";
import { errorMessage, serversHostApi } from "@/panel/api";
import type { Server, ServerProcessInfo } from "@/shared/api/types";
import { Pagination } from "@/shared/components/layout/Pagination";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { processStateLabel } from "../containers/containerFormat";
import { TabError } from "../ServerBits";
import { SignalDialog } from "../processes/SignalDialog";
import { capabilityUnavailable, supportsCapability } from "../serverCapabilities";
import { formatBytes, isOnline } from "../serverFormat";
import { useServerCommand } from "../useServerCommand";

const PAGE_SIZE = 50;

/** 进程与监听端口：支持多核 CPU% 精确展示、命令行截断、状态本地化与分页。 */
export function ServerProcessesTab({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const canOperate = hasPermission(user, "servers.operate")
    && server.status === "active"
    && !server.readOnly;
  const [sort, setSort] = useState<"cpu" | "memory">("cpu");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [pending, setPending] = useState<ServerProcessInfo | null>(null);
  const command = useServerCommand(server.id);

  const processes = useQuery({
    queryKey: ["server-processes", server.id, sort],
    queryFn: () => serversHostApi.processes(server.id, 500, sort),
    placeholderData: keepPreviousData,
    refetchInterval: 10_000,
    refetchIntervalInBackground: false,
    enabled: server.agent?.status === "online" || server.agent?.status === "degraded",
  });

  if (!supportsCapability(server, "processes")) {
    const reason = capabilityUnavailable(t, server, "processes");
    return <EmptyState title={reason.title} description={reason.description} />;
  }

  if (processes.isError && !processes.data) {
    return <TabError onRetry={() => { void processes.refetch(); }} />;
  }

  if (!isOnline(server)) {
    return <EmptyState title={t("servers.processes.offline")} />;
  }

  const keyword = search.trim().toLowerCase();
  const rows = (processes.data?.processes ?? []).filter((row) => keyword.length === 0
    || row.name.toLowerCase().includes(keyword)
    || row.user.toLowerCase().includes(keyword)
    || row.command.toLowerCase().includes(keyword)
    || String(row.pid) === keyword);

  const totalPages = Math.max(1, Math.ceil(rows.length / PAGE_SIZE));
  const safePage = Math.min(page, totalPages);
  const pageRows = rows.slice((safePage - 1) * PAGE_SIZE, safePage * PAGE_SIZE);

  const ports = (processes.data?.ports ?? []).filter((row) => keyword.length === 0
    || row.processName.toLowerCase().includes(keyword)
    || String(row.port).includes(keyword)
    || row.localAddress.includes(keyword));

  const processColumns: ResourceColumn<ServerProcessInfo>[] = [
    { key: "pid", label: t("servers.processes.pid"), rowHeader: true,
      cell: (row) => <span className="servers-mono">{row.pid}</span> },
    { key: "name", label: t("servers.processes.name"),
      cell: (row) => (
        <div className="workspace-record">
          <span>{row.name || "—"}</span>
          <small className="servers-mono servers-cmd-clamp" title={row.command || undefined}>
            {row.command || "—"}
          </small>
        </div>
      ) },
    { key: "user", label: t("servers.processes.user"), cell: (row) => row.user || "—" },
    { key: "cpu", label: t("servers.processes.cpu"),
      cell: (row) => (
        <span className="servers-mono">
          {Number.isFinite(row.cpuPercent) ? `${Math.max(0, row.cpuPercent).toFixed(1)}%` : "—"}
        </span>
      ) },
    { key: "memory", label: t("servers.processes.memory"),
      cell: (row) => <span className="servers-mono">{formatBytes(row.memoryBytes)}</span> },
    { key: "state", label: t("servers.processes.state"),
      cell: (row) => {
        const code = row.state.trim().toUpperCase().slice(0, 1);
        return (
          <StatusBadge tone={code === "R" ? "success" : code === "Z" ? "danger" : "neutral"}>
            {processStateLabel(row.state, lang)}
          </StatusBadge>
        );
      } },
    { key: "actions", label: t("servers.actions"), cell: (row) => canOperate && row.pid > 1 ? (
      <Button size="small" variant="quiet" onClick={() => setPending(row)}>
        <ShieldAlert size={15} aria-hidden="true" />{t("servers.processes.signalAction")}
      </Button>
    ) : <span className="servers-empty-hint">—</span> },
  ];

  const portColumns: ResourceColumn<(typeof ports)[number]>[] = [
    { key: "port", label: t("servers.processes.port"), rowHeader: true,
      cell: (row) => <span className="servers-mono">{row.port}</span> },
    { key: "protocol", label: t("servers.processes.protocol"),
      cell: (row) => <span className="servers-mono">{row.protocol}</span> },
    { key: "address", label: t("servers.processes.address"),
      cell: (row) => <span className="servers-mono">{row.localAddress || "*"}</span> },
    { key: "state", label: t("servers.processes.state"), cell: (row) => row.state || "—" },
    { key: "pid", label: t("servers.processes.pid"),
      cell: (row) => <span className="servers-mono">{row.pid || "—"}</span> },
    { key: "process", label: t("servers.processes.name"),
      cell: (row) => row.processName || "—" },
  ];

  return (
    <>
      <div className="servers-toolbar servers-toolbar--end">
        <FormField id="process-search" label={t("servers.processes.search")} className="servers-grow">
          <Input
            value={search}
            placeholder={t("servers.processes.searchPlaceholder")}
            onChange={(event) => {
              setSearch(event.target.value);
              setPage(1);
            }}
          />
        </FormField>
        <FormField id="process-sort" label={t("servers.processes.sort")}>
          <Select value={sort} onChange={(event) => { setSort(event.target.value as "cpu" | "memory"); setPage(1); }}>
            <option value="cpu">{t("servers.processes.sortCpu")}</option>
            <option value="memory">{t("servers.processes.sortMemory")}</option>
          </Select>
        </FormField>
        <Button size="small" variant="secondary" busy={processes.isFetching}
          onClick={() => { void processes.refetch(); }}>
          <RefreshCw size={15} aria-hidden="true" />{t("servers.processes.refresh")}
        </Button>
      </div>

      {processes.data?.truncated ? (
        <p className="servers-note" role="status">{t("servers.processes.truncated")}</p>
      ) : null}

      {command.isError ? (
        <p className="servers-note" role="alert">{errorMessage(command.error)}</p>
      ) : null}

      <WorkspaceSection title={t("servers.processes.processes")}>
        {!processes.data && processes.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={6} />
        ) : rows.length === 0 ? (
          <EmptyState plain title={t("servers.processes.noProcesses")} />
        ) : (
          <>
            <ResourceTable caption={t("servers.processes.processes")} rows={pageRows}
              columns={processColumns} rowKey={(row) => row.pid} />
            {rows.length > PAGE_SIZE ? (
              <div className="workspace-list-foot">
                <Pagination page={safePage} pageSize={PAGE_SIZE} total={rows.length} onPage={setPage} />
              </div>
            ) : null}
          </>
        )}
      </WorkspaceSection>

      <WorkspaceSection title={t("servers.processes.ports")}>
        {ports.length === 0 ? (
          <EmptyState plain title={t("servers.processes.noPorts")} />
        ) : (
          <ResourceTable caption={t("servers.processes.ports")} rows={ports}
            columns={portColumns} rowKey={(row) => `${row.protocol}-${row.localAddress}-${row.port}-${row.pid}`} />
        )}
      </WorkspaceSection>

      {pending ? (
        <SignalDialog
          pid={pending.pid}
          processName={pending.name || pending.command}
          busy={command.isPending}
          onConfirm={(signal) => {
            command.mutate(
              {
                action: "process.signal",
                target: String(pending.pid),
                parametersJson: JSON.stringify({ signal }),
              },
              {
                onSuccess: () => {
                  setPending(null);
                },
              },
            );
          }}
          onClose={() => setPending(null)}
        />
      ) : null}
    </>
  );
}
