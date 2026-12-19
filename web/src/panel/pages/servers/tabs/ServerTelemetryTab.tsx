import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { serversApi } from "@/panel/api";
import type { Server } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { ServerCapabilitySummary } from "../ServerCapabilitySummary";
import { ServerNetworkPanel } from "../ServerNetworkPanel";
import { TabError } from "../ServerBits";
import { formatBytes, isOnline } from "../serverFormat";
import { TelemetryCharts } from "../TelemetryCharts";
import { ServerInterfacesPanel } from "./ServerInterfacesPanel";
import { useServerLiveStream } from "./useServerLiveStream";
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
    placeholderData: keepPreviousData,
    // 离线时放慢但仍轮询，代理重连后无需等服务器详情刷新。
    refetchInterval: serverOnline ? 10_000 : 30_000,
    refetchIntervalInBackground: false,
  });

  const agentStatus = telemetry.data?.agent?.status ?? server.agent?.status;
  const online = agentStatus === "online" || agentStatus === "degraded";

  // 1s 实时窗口优先走 SSE 推送流；断开/异常时自动退回 2s 轮询。
  const liveEnabled = online && (windowKey === "live" || windowKey === "10m");
  const liveStream = useServerLiveStream(server.id, liveEnabled && windowKey === "live");
  const pollEnabled = liveEnabled && (windowKey === "10m" || liveStream.fallback);
  const live = useQuery({
    queryKey: ["server-telemetry-live", server.id],
    queryFn: () => serversApi.telemetryLive(server.id),
    enabled: pollEnabled,
    placeholderData: keepPreviousData,
    refetchInterval: pollEnabled ? 2_000 : false,
    refetchIntervalInBackground: false,
  });

  if (telemetry.isError && !telemetry.data) {
    return <TabError onRetry={() => { void telemetry.refetch(); }} />;
  }

  const agent = telemetry.data?.agent ?? server.agent;
  const liveSamples = windowKey === "live" && liveStream.samples.length > 0
    ? liveStream.samples
    : (live.data ?? []);
  const data = liveEnabled && agent && liveSamples.length > 0
    ? {
        agent: { ...agent, reportIntervalSeconds: 1 },
        window: windowKey,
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

      <WorkspaceSection title={t("servers.telemetry.title")}>
        <TelemetryCharts
          data={data}
          cores={agent?.cpuCores}
          windowKey={windowKey}
          onWindowChange={changeWindow}
        />
        <ServerInterfacesPanel serverId={server.id} windowKey={windowKey} online={online} />
      </WorkspaceSection>

      <WorkspaceSection title={t("servers.telemetry.specs")}>
        {agent?.lastError ? (
          <p className="f-notice f-notice--danger" role="alert">
            <strong>{t("servers.telemetry.lastError")}：</strong>
            {agent.lastError}
          </p>
        ) : null}

        <dl className="servers-spec-grid">
          <Spec label={t("servers.telemetry.hostname")} value={server.hostname ?? "—"} />
          <Spec label={t("servers.telemetry.os")} value={agent ? `${agent.os ?? "—"} · ${agent.arch ?? "—"}` : "—"} />
          <Spec label={t("servers.telemetry.kernel")} value={agent?.kernel ?? "—"} />
          <Spec label={t("servers.telemetry.cores")} value={agent?.cpuCores ?? "—"} />
          <Spec label={t("servers.telemetry.memory")} value={formatBytes(agent?.memoryTotalBytes)} />
          <Spec label={t("servers.telemetry.agentVersion")} value={agent?.agentVersion ? `v${agent.agentVersion}` : "—"} />
          <Spec label={t("servers.telemetry.connectedAt")} value={formatDateTime(agent?.connectedAt, lang)} />
          <Spec label={t("servers.telemetry.lastHeartbeat")} value={formatDateTime(agent?.lastHeartbeatAt, lang)} />
          <Spec label={t("servers.telemetry.privateIp")} value={server.privateIp ?? "—"} />
          <Spec label={t("servers.telemetry.tunnelIp")} value={server.tunnelIp ?? "—"} />
          <Spec label={t("servers.telemetry.publicIp")} value={server.publicIp ?? "—"} />
        </dl>

        <ServerNetworkPanel server={server} />
        <ServerCapabilitySummary server={server} />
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
