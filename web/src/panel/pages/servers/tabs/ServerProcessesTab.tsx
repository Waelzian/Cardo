import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { RefreshCw } from "lucide-react";
import { useState } from "react";
import { errorMessage, serversHostApi } from "@/panel/api";
import type { Server, ServerProcessInfo } from "@/shared/api/types";
import { Summary } from "@/shared/components/layout/Summary";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge, SummarySkeleton, TableSkeleton } from "@/shared/components/ui/Feedback";
import { FilterChips } from "@/shared/components/ui/FilterChips";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { processStateLabel } from "../containers/containerFormat";
import { TabError } from "../ServerBits";
import { ProcessDetailDialog } from "../processes/ProcessDetailDialog";
import { SignalDialog } from "../processes/SignalDialog";
import { filterGroups, groupProcesses, stateCode, type ProcessGroup, type ProcessView } from "../processes/processModel";
import { capabilityUnavailable, supportsCapability } from "../serverCapabilities";
import { formatBytes, isOnline } from "../serverFormat";
import { useServerCommand } from "../useServerCommand";
import "../processes/processes.css";

/** 进程与监听端口：按进程名分组、默认隐藏原始命令行，详情内联动端口与信号操作。 */
export function ServerProcessesTab({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const canOperate = hasPermission(user, "servers.operate")
    && server.status === "active"
    && !server.readOnly;
  const [sort, setSort] = useState<"cpu" | "memory">("cpu");
  const [search, setSearch] = useState("");
  const [view, setView] = useState<ProcessView>("all");
  const [selectedKey, setSelectedKey] = useState<string | null>(null);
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

  const allProcesses = processes.data?.processes ?? [];
  const allPorts = processes.data?.ports ?? [];
  const allGroups = groupProcesses(allProcesses, allPorts, sort);
  const groups = filterGroups(allGroups, search, view);
  const keyword = search.trim().toLowerCase();
  const ports = keyword
    ? allPorts.filter((port) => port.processName.toLowerCase().includes(keyword)
      || String(port.port).includes(keyword) || port.localAddress.includes(keyword))
    : allPorts;
  const zombies = allProcesses.filter((item) => stateCode(item.state) === "Z").length;
  const selectedGroup = selectedKey ? allGroups.find((group) => group.key === selectedKey) ?? null : null;

  const summary = [
    { label: t("servers.processes.summaryTotal"), value: allProcesses.length },
    { label: t("servers.processes.summaryGroups"), value: allGroups.length },
    { label: t("servers.processes.summaryPorts"), value: allPorts.length },
    { label: t("servers.processes.summaryMemory"), value: formatBytes(allProcesses.reduce((sum, item) => sum + Math.max(0, item.memoryBytes), 0)) },
    { label: t("servers.processes.summaryZombies"), value: zombies },
    { label: t("servers.processes.summaryCollected"), value: processes.data?.collectedAt ? formatDateTime(processes.data.collectedAt, lang) : "—" },
  ];

  const groupColumns: ResourceColumn<ProcessGroup>[] = [
    {
      key: "name", label: t("servers.processes.name"), rowHeader: true,
      cell: (group) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => setSelectedKey(group.key)}>
            {group.name}
          </button>
          <small>{t("servers.processes.groupCount", { count: group.count })}
            {group.users.length > 0 ? ` · ${t("servers.processes.groupUsers", { users: group.users.slice(0, 3).join(", ") })}` : ""}
          </small>
        </div>
      ),
    },
    {
      key: "cpu", label: t("servers.processes.cpu"),
      cell: (group) => <span className="servers-mono">{group.cpuPercent.toFixed(1)}%</span>,
    },
    {
      key: "memory", label: t("servers.processes.memory"),
      cell: (group) => <span className="servers-mono">{formatBytes(group.memoryBytes)}</span>,
    },
    {
      key: "state", label: t("servers.processes.state"),
      cell: (group) => {
        const code = stateCode(group.state);
        return (
          <StatusBadge tone={code === "R" ? "success" : code === "Z" ? "danger" : "neutral"}>
            {processStateLabel(group.state, lang)}
          </StatusBadge>
        );
      },
    },
    {
      key: "ports", label: t("servers.processes.ports"),
      cell: (group) => group.ports.length > 0
        ? <span className="servers-mono">{t("servers.processes.groupPorts", { count: group.ports.length })}</span>
        : "—",
    },
    {
      key: "actions", label: t("servers.actions"),
      cell: (group) => (
        <Button size="small" variant="quiet" onClick={() => setSelectedKey(group.key)}>
          {t("servers.processes.groupAction")}
        </Button>
      ),
    },
  ];

  const portColumns: ResourceColumn<(typeof allPorts)[number]>[] = [
    { key: "port", label: t("servers.processes.port"), rowHeader: true,
      cell: (port) => <span className="servers-mono">{port.port}</span> },
    { key: "protocol", label: t("servers.processes.protocol"),
      cell: (port) => <span className="servers-mono">{port.protocol.toUpperCase()}</span> },
    { key: "address", label: t("servers.processes.address"),
      cell: (port) => <span className="servers-mono">{port.localAddress || "*"}</span> },
    { key: "state", label: t("servers.processes.state"),
      cell: (port) => port.state.toUpperCase() === "LISTEN" ? t("servers.processes.portListening") : (port.state || "—") },
    { key: "pid", label: t("servers.processes.pid"),
      cell: (port) => <span className="servers-mono">{port.pid || "—"}</span> },
    { key: "process", label: t("servers.processes.name"),
      cell: (port) => (
        <button type="button" className="workspace-record-link processes-port-link"
          onClick={() => {
            const owner = allGroups.find((group) => group.ports.includes(port));
            if (owner) setSelectedKey(owner.key);
          }}>
          {port.processName || "—"}
        </button>
      ) },
  ];

  return (
    <div className="processes-workspace">
      {processes.data ? <Summary items={summary} name="server-processes" /> : <SummarySkeleton label={t("common.loading")} cells={6} />}

      <div className="workspace-toolbar processes-toolbar">
        <FormField id="process-search" label={t("servers.processes.search")} className="servers-grow">
          <Input value={search} placeholder={t("servers.processes.searchPlaceholder")}
            onChange={(event) => setSearch(event.target.value)} />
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

      <div className="processes-filters">
        <FilterChips
          ariaLabel={t("servers.processes.processes")}
          value={view}
          onChange={setView}
          items={[
            { value: "all", label: t("servers.processes.viewAll"), count: allGroups.length },
            { value: "listening", label: t("servers.processes.viewListening"), count: allGroups.filter((g) => g.ports.length > 0).length },
            { value: "zombie", label: t("servers.processes.viewZombie"), count: allGroups.filter((g) => stateCode(g.state) === "Z").length },
          ]}
        />
        <p className="f-field__hint processes-hint">{t("servers.processes.hostHint")}</p>
      </div>

      {processes.data?.truncated ? (
        <p className="servers-note" role="status">{t("servers.processes.truncated")}</p>
      ) : null}
      {command.isError ? <p className="servers-note" role="alert">{errorMessage(command.error)}</p> : null}

      <div className="processes-layout">
        <WorkspaceSection title={`${t("servers.processes.processes")} · ${groups.length}`}>
          {!processes.data && processes.isLoading ? (
            <TableSkeleton label={t("common.loading")} columns={6} />
          ) : groups.length === 0 ? (
            <EmptyState plain title={t("servers.processes.noProcesses")} description={t("servers.processes.noMatchHint")} />
          ) : (
            <ResourceTable caption={t("servers.processes.processes")} rows={groups}
              columns={groupColumns} rowKey={(group) => group.key} />
          )}
        </WorkspaceSection>

        <WorkspaceSection title={`${t("servers.processes.ports")} · ${ports.length}`}>
          {!processes.data && processes.isLoading ? (
            <TableSkeleton label={t("common.loading")} columns={3} />
          ) : ports.length === 0 ? (
            <EmptyState plain title={t("servers.processes.noPorts")} />
          ) : (
            <ResourceTable caption={t("servers.processes.ports")} rows={ports}
              columns={portColumns} rowKey={(port) => `${port.protocol}-${port.localAddress}-${port.port}-${port.pid}`} />
          )}
        </WorkspaceSection>
      </div>

      {selectedGroup ? (
        <ProcessDetailDialog
          group={selectedGroup}
          canOperate={canOperate}
          onSignal={(process) => { setPending(process); setSelectedKey(null); }}
          onClose={() => setSelectedKey(null)}
        />
      ) : null}

      {pending ? (
        <SignalDialog
          pid={pending.pid}
          processName={pending.name || pending.command}
          busy={command.isPending}
          onConfirm={(signal) => {
            command.mutate(
              { action: "process.signal", target: String(pending.pid), parametersJson: JSON.stringify({ signal }) },
              { onSuccess: () => { setPending(null); void processes.refetch(); } },
            );
          }}
          onClose={() => setPending(null)}
        />
      ) : null}
    </div>
  );
}
