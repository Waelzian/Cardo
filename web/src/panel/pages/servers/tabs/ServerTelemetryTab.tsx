import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { serversApi } from "@/panel/api";
import type { Server } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { TabError } from "../ServerBits";
import { formatBytes, isOnline } from "../serverFormat";
import { TelemetryCharts } from "../TelemetryCharts";
import {
  readTelemetryWindow,
  writeTelemetryWindow,
  type TelemetryWindowKey,
} from "../telemetryWindow";

export function ServerTelemetryTab({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const serverOnline = isOnline(server);
  const [windowKey, setWindowKey] = useState<TelemetryWindowKey>(readTelemetryWindow);
  const telemetry = useQuery({
    queryKey: ["server-telemetry", server.id, windowKey],
    queryFn: () => serversApi.telemetry(server.id, windowKey),
    // 离线时放慢但仍轮询，代理重连后无需等服务器详情刷新。
    refetchInterval: serverOnline ? 10_000 : 30_000,
  });

  const agentStatus = telemetry.data?.agent?.status ?? server.agent?.status;
  const online = agentStatus === "online" || agentStatus === "degraded";

  // 10 分钟窗口优先使用控制面 1s 内存序列；历史窗口仍读 15s/1min 落库数据。
  const liveEnabled = online && windowKey === "10m";
  const live = useQuery({
    queryKey: ["server-telemetry-live", server.id],
    queryFn: () => serversApi.telemetryLive(server.id),
    enabled: liveEnabled,
    refetchInterval: liveEnabled ? 2_000 : false,
  });

  if (telemetry.isError && !telemetry.data) {
    return <TabError onRetry={() => { void telemetry.refetch(); }} />;
  }

  const agent = telemetry.data?.agent ?? server.agent;
  const liveSamples = live.data ?? [];
  const data = liveEnabled && agent && liveSamples.length > 0
    ? {
        agent: { ...agent, reportIntervalSeconds: 1 },
        window: "10m",
        from: liveSamples[0].sampledAt,
        to: new Date().toISOString(),
        bucketSeconds: 1,
        latest: liveSamples[liveSamples.length - 1],
        samples: liveSamples,
      }
    : telemetry.data;
  const changeWindow = (next: TelemetryWindowKey) => {
    setWindowKey(next);
    writeTelemetryWindow(next);
  };

  return (
    <>
      {!online ? <p className="servers-note" role="status">{t("servers.telemetry.offline")}</p> : null}

      <WorkspaceSection title={t("servers.telemetry.specs")}>
        <dl className="servers-spec-grid">
          <Spec label={t("servers.telemetry.hostname")} value={server.hostname ?? "—"} />
          <Spec label={t("servers.telemetry.privateIp")} value={server.privateIp ?? "—"} />
          <Spec label={t("servers.telemetry.tunnelIp")} value={server.tunnelIp ?? "—"} />
          <Spec label={t("servers.telemetry.publicIp")} value={server.publicIp ?? "—"} />
          <Spec label={t("servers.telemetry.instance")} value={agent?.hostInstance ?? "—"} />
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
        <TelemetryCharts
          data={data}
          cores={agent?.cpuCores}
          windowKey={windowKey}
          onWindowChange={changeWindow}
        />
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
