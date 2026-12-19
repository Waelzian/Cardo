import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { serversApi } from "@/panel/api";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { ServerInterfaceSummary } from "@/shared/api/types";
import { formatBps, formatBytes } from "../../realtime/trafficFormat";
import type { TelemetryWindowKey } from "../telemetryWindow";

const VIRTUAL_NIC_RE = /^(lo|docker\d*|br-|veth|virbr|cni|flannel|calico|kube-)/i;

export function ServerInterfacesPanel({
  serverId,
  windowKey,
  online,
}: {
  serverId: string;
  windowKey: TelemetryWindowKey;
  online: boolean;
}) {
  const { t } = useI18n();
  const [showVirtual, setShowVirtual] = useState(false);

  const query = useQuery({
    queryKey: ["server-telemetry-interfaces", serverId, windowKey],
    queryFn: () => serversApi.interfaces(serverId, windowKey),
    placeholderData: keepPreviousData,
    refetchInterval: online ? (windowKey === "live" ? 3_000 : 15_000) : 30_000,
    refetchIntervalInBackground: false,
  });

  const all = query.data?.interfaces ?? [];
  const primary = all.filter((item) => !VIRTUAL_NIC_RE.test(item.iface));
  const virtualCount = all.length - primary.length;
  const rows = showVirtual || primary.length === 0 ? all : primary;

  const columns: ResourceColumn<ServerInterfaceSummary>[] = [
    { key: "iface", label: t("servers.telemetry.ifaceName"), rowHeader: true, cell: (row) => <span className="mono">{row.iface}</span> },
    { key: "rx", label: t("servers.telemetry.netRx"), cell: (row) => <span className="mono">{formatBps(row.rxBytesSec)}</span> },
    { key: "tx", label: t("servers.telemetry.netTx"), cell: (row) => <span className="mono">{formatBps(row.txBytesSec)}</span> },
    { key: "rxTotal", label: t("servers.telemetry.rxTotal"), cell: (row) => <span className="mono">{formatBytes(row.rxTotalBytes)}</span> },
    { key: "txTotal", label: t("servers.telemetry.txTotal"), cell: (row) => <span className="mono">{formatBytes(row.txTotalBytes)}</span> },
  ];

  return (
    <div className="f-stack">
      <div className="servers-toolbar">
        <strong>{t("servers.telemetry.interfaces")}</strong>
        <span className="servers-toolbar-spacer" />
        {virtualCount > 0 && primary.length > 0 ? (
          <Button size="small" variant="quiet" onClick={() => setShowVirtual((v) => !v)}>
            {showVirtual ? t("servers.network.hideVirtual") : `${t("servers.network.showVirtual")} (${virtualCount})`}
          </Button>
        ) : null}
      </div>
      {rows.length === 0 ? (
        <EmptyState plain title={t("servers.telemetry.interfacesEmpty")} />
      ) : (
        <ResourceTable
          caption={t("servers.telemetry.interfaces")}
          rows={rows}
          columns={columns}
          rowKey={(row) => row.iface}
        />
      )}
    </div>
  );
}
