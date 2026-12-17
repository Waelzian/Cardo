import { useQuery } from "@tanstack/react-query";
import { RefreshCw, ShieldAlert } from "lucide-react";
import { useState } from "react";
import { errorMessage, serversHostApi } from "@/panel/api";
import type { Server, ServerProcessInfo } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { TabError } from "../ServerBits";
import { SignalDialog } from "../processes/SignalDialog";
import { supportsCapability } from "../serverCapabilities";
import { formatBytes, formatPercent, isOnline } from "../serverFormat";
import { useServerCommand } from "../useServerCommand";

/** 进程与监听端口：按需查询，不做时序存储；结束进程走受控命令与审批。 */
export function ServerProcessesTab({ server }: { server: Server }) {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const canOperate = hasPermission(user, "servers.operate")
    && server.status === "active"
    && !server.readOnly;
  const [sort, setSort] = useState<"cpu" | "memory">("cpu");
  const [search, setSearch] = useState("");
  const [pending, setPending] = useState<ServerProcessInfo | null>(null);
  const command = useServerCommand(server.id);

  const processes = useQuery({
    queryKey: ["server-processes", server.id, sort],
    queryFn: () => serversHostApi.processes(server.id, 500, sort),
    refetchInterval: 10_000,
    enabled: server.agent?.status === "online" || server.agent?.status === "degraded",
  });

  if (!supportsCapability(server, "processes")) {
    return (
      <EmptyState
        title={t("gateway.capability.reason.capability_unavailable")}
        description={t("gateway.capability.remediation.capability_unavailable")}
      />
    );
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
          <small className="servers-mono">{row.command || "—"}</small>
        </div>
      ) },
    { key: "user", label: t("servers.processes.user"), cell: (row) => row.user || "—" },
    { key: "cpu", label: t("servers.processes.cpu"),
      cell: (row) => <span className="servers-mono">{formatPercent(row.cpuPercent)}</span> },
    { key: "memory", label: t("servers.processes.memory"),
      cell: (row) => <span className="servers-mono">{formatBytes(row.memoryBytes)}</span> },
    { key: "state", label: t("servers.processes.state"),
      cell: (row) => (
        <StatusBadge tone={row.state === "R" ? "success" : row.state === "Z" ? "danger" : "neutral"}>
          {row.state || "—"}
        </StatusBadge>
      ) },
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
      <div className="servers-toolbar">
        <FormField id="process-search" label={t("servers.processes.search")} className="servers-grow">
          <Input
            value={search}
            placeholder={t("servers.processes.searchPlaceholder")}
            onChange={(event) => setSearch(event.target.value)}
          />
        </FormField>
        <FormField id="process-sort" label={t("servers.processes.sort")}>
          <Select value={sort} onChange={(event) => setSort(event.target.value as "cpu" | "memory")}>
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
        {processes.isLoading ? (
          <TableSkeleton label={t("common.loading")} columns={6} />
        ) : rows.length === 0 ? (
          <EmptyState title={t("servers.processes.noProcesses")} />
        ) : (
          <ResourceTable caption={t("servers.processes.processes")} rows={rows}
            columns={processColumns} rowKey={(row) => row.pid} />
        )}
      </WorkspaceSection>

      <WorkspaceSection title={t("servers.processes.ports")}>
        {ports.length === 0 ? (
          <EmptyState title={t("servers.processes.noPorts")} />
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
                  notify("success", t("servers.processes.signalQueued"));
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
