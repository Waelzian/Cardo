import { useQuery } from "@tanstack/react-query";
import { serversApi } from "@/api";
import type { Server, ServerMetricSample } from "@/api/types";
import { WorkspaceSection } from "@/components/layout/FocusWorkspace";
import { ResourceTable, type ResourceColumn } from "@/components/layout/ResourceTable";
import { EmptyState } from "@/components/ui/Feedback";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { TabError, UsageMeter } from "../ServerBits";
import {
  diskPercent,
  formatBytes,
  formatPercent,
  formatRate,
  isOnline,
  parseDisks,
} from "../serverFormat";

export function ServerTelemetryTab({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const online = isOnline(server);
  const telemetry = useQuery({
    queryKey: ["server-telemetry", server.id],
    queryFn: () => serversApi.telemetry(server.id, 60),
    refetchInterval: online ? 10_000 : false,
  });

  if (telemetry.isError && !telemetry.data) {
    return <TabError onRetry={() => { void telemetry.refetch(); }} />;
  }

  const agent = telemetry.data?.agent ?? server.agent;
  const samples = telemetry.data?.samples ?? [];
  const latest = samples[0];
  const disks = parseDisks(latest?.disks);
  const memoryPercent = latest && latest.memoryTotalBytes > 0
    ? (latest.memoryUsedBytes / latest.memoryTotalBytes) * 100
    : 0;

  const columns: ResourceColumn<ServerMetricSample>[] = [
    { key: "time", label: t("servers.telemetry.sampledAt"), rowHeader: true,
      cell: (sample) => formatDateTime(sample.sampledAt, lang) },
    { key: "cpu", label: t("servers.telemetry.cpu"), cell: (sample) => formatPercent(sample.cpuPercent) },
    { key: "memory", label: t("servers.telemetry.memoryUsed"),
      cell: (sample) => `${formatPercent(sample.memoryTotalBytes > 0
        ? (sample.memoryUsedBytes / sample.memoryTotalBytes) * 100
        : 0)} · ${formatBytes(sample.memoryUsedBytes)}` },
    { key: "load", label: t("servers.telemetry.load"), cell: (sample) => sample.load1m.toFixed(2) },
    { key: "rx", label: t("servers.telemetry.netRx"), cell: (sample) => formatRate(sample.netRxBytesSec) },
    { key: "tx", label: t("servers.telemetry.netTx"), cell: (sample) => formatRate(sample.netTxBytesSec) },
  ];

  return (
    <>
      {!online ? <p className="servers-note" role="status">{t("servers.telemetry.offline")}</p> : null}

      <WorkspaceSection title={t("servers.telemetry.specs")}>
        <dl className="servers-spec-grid">
          <Spec label={t("servers.telemetry.hostname")} value={agent?.hostInstance ?? server.hostname ?? "—"} />
          <Spec label={t("servers.telemetry.os")} value={agent ? `${agent.os ?? "—"} · ${agent.arch ?? "—"}` : "—"} />
          <Spec label={t("servers.telemetry.kernel")} value={agent?.kernel ?? "—"} />
          <Spec label={t("servers.telemetry.cores")} value={agent?.cpuCores ?? "—"} />
          <Spec label={t("servers.telemetry.memory")} value={formatBytes(agent?.memoryTotalBytes)} />
          <Spec label={t("servers.telemetry.agentVersion")} value={agent?.agentVersion ?? "—"} />
          <Spec label={t("servers.telemetry.connectedAt")} value={formatDateTime(agent?.connectedAt, lang)} />
          <Spec label={t("servers.telemetry.lastHeartbeat")} value={formatDateTime(agent?.lastHeartbeatAt, lang)} />
          {agent?.lastError ? (
            <Spec label={t("servers.telemetry.lastError")} value={agent.lastError} />
          ) : null}
        </dl>
      </WorkspaceSection>

      <WorkspaceSection title={t("servers.telemetry.title")}>
        {latest ? (
          <div className="servers-spec-grid">
            <UsageMeter percent={latest.cpuPercent} label={t("servers.telemetry.cpu")} />
            <UsageMeter
              percent={memoryPercent}
              label={t("servers.telemetry.memoryUsed")}
              detail={`${formatBytes(latest.memoryUsedBytes)} / ${formatBytes(latest.memoryTotalBytes)}`}
            />
            <div>
              <span className="f-field__label">{t("servers.telemetry.load")}</span>
              <p className="servers-mono">{latest.load1m.toFixed(2)}</p>
            </div>
            <div>
              <span className="f-field__label">{t("servers.telemetry.netRx")}</span>
              <p className="servers-mono">{formatRate(latest.netRxBytesSec)}</p>
            </div>
            <div>
              <span className="f-field__label">{t("servers.telemetry.netTx")}</span>
              <p className="servers-mono">{formatRate(latest.netTxBytesSec)}</p>
            </div>
          </div>
        ) : (
          <EmptyState title={t("servers.telemetry.noSamples")} />
        )}

        {disks.length > 0 ? (
          <>
            <div className="servers-subhead">
              <h3>{t("servers.telemetry.disks")}</h3>
            </div>
            <ul className="servers-disk-list">
              {disks.map((disk) => (
                <li key={`${disk.device}:${disk.mount}`}>
                  <UsageMeter
                    percent={diskPercent(disk)}
                    label={disk.mount}
                    detail={`${formatBytes(disk.usedBytes)} / ${formatBytes(disk.totalBytes)}`}
                  />
                </li>
              ))}
            </ul>
          </>
        ) : null}
      </WorkspaceSection>

      <WorkspaceSection title={t("servers.telemetry.samples")}>
        {samples.length === 0 ? (
          <EmptyState title={t("servers.telemetry.noSamples")} />
        ) : (
          <ResourceTable
            caption={t("servers.telemetry.samples")}
            rows={samples.slice(0, 30)}
            columns={columns}
            rowKey={(sample) => sample.sampledAt}
          />
        )}
      </WorkspaceSection>
    </>
  );
}

function Spec({ label, value }: { label: string; value: string | number }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd>{value}</dd>
    </div>
  );
}
