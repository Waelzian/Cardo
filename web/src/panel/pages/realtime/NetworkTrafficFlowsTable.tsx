import type { NetworkTrafficFlowItem, TrafficGroupBy } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatBps, formatBytes, formatPct } from "./trafficFormat";

type Props = {
  groupBy: TrafficGroupBy;
  onGroupByChange: (next: TrafficGroupBy) => void;
  items: NetworkTrafficFlowItem[];
};

const GROUPS: readonly {
  key: TrafficGroupBy;
  labelKey:
    | "networkTraffic.group.flow"
    | "networkTraffic.group.port"
    | "networkTraffic.group.protocol"
    | "networkTraffic.group.src_ip"
    | "networkTraffic.group.service";
}[] = [
  { key: "flow", labelKey: "networkTraffic.group.flow" },
  { key: "port", labelKey: "networkTraffic.group.port" },
  { key: "protocol", labelKey: "networkTraffic.group.protocol" },
  { key: "src_ip", labelKey: "networkTraffic.group.src_ip" },
  { key: "service", labelKey: "networkTraffic.group.service" },
];

function formatEndpoint(item: NetworkTrafficFlowItem, groupBy: TrafficGroupBy): string {
  if (groupBy === "service") {
    return `${item.serviceName ?? "unknown"} ${item.dstIp ?? "/"}`;
  }
  if (groupBy === "port") {
    return `${item.protocol}:${item.dstPort || "*"}`;
  }
  if (groupBy === "protocol") {
    return item.protocol;
  }
  if (groupBy === "src_ip") {
    return item.srcIp || item.key;
  }
  return `${item.srcIp || "?"} → ${item.dstIp || "?"}:${item.dstPort || "*"}`;
}

export function NetworkTrafficFlowsTable({ groupBy, onGroupByChange, items }: Props) {
  const { t } = useI18n();
  const isService = groupBy === "service";

  return (
    <section className="nt-card">
      <div className="nt-card__head">
        <h3 className="nt-card__title">{t("networkTraffic.table.title")}</h3>
        <div className="live-obs-pills" role="group">
          {GROUPS.map((g) => (
            <button
              key={g.key}
              type="button"
              className="live-obs-pill"
              aria-pressed={groupBy === g.key}
              onClick={() => onGroupByChange(g.key)}
            >
              {t(g.labelKey)}
            </button>
          ))}
        </div>
      </div>

      {items.length === 0 ? (
        <p className="nt-empty">{t("networkTraffic.table.empty")}</p>
      ) : (
        <div className="nt-table-wrap">
          <table className="nt-table">
            <thead>
              <tr>
                <th>{t("networkTraffic.table.endpoint")}</th>
                <th>{t("networkTraffic.table.protocol")}</th>
                <th>{t("networkTraffic.table.direction")}</th>
                <th>{isService ? t("networkTraffic.table.rateReq") : t("networkTraffic.table.rate")}</th>
                <th>{isService ? t("networkTraffic.table.totalReq") : t("networkTraffic.table.total")}</th>
                <th>{t("networkTraffic.table.share")}</th>
              </tr>
            </thead>
            <tbody>
              {items.map((item) => {
                const endpoint = formatEndpoint(item, groupBy);
                const dirLabel = item.direction === "inbound"
                  ? t("networkTraffic.dir.inbound")
                  : item.direction === "outbound"
                    ? t("networkTraffic.dir.outbound")
                    : t("networkTraffic.dir.all");
                return (
                <tr key={item.key}>
                  <td className="nt-mono">
                    <span className="nt-endpoint-clamp" title={endpoint}>{endpoint}</span>
                    {item.longLived ? (
                      <span className="nt-badge nt-badge--long">{t("networkTraffic.table.longLived")}</span>
                    ) : null}
                  </td>
                  <td>
                    <span className="nt-badge">{item.protocol}</span>
                  </td>
                  <td>
                    <span
                      className={`nt-badge ${item.direction === "inbound"
                        ? "nt-badge--in"
                        : item.direction === "outbound"
                          ? "nt-badge--out"
                          : ""}`}
                    >
                      {dirLabel}
                    </span>
                  </td>
                  <td className="nt-mono">
                    {isService ? `${(item.rps ?? 0).toFixed(2)} req/s` : formatBps(item.bytesPerSec)}
                  </td>
                  <td className="nt-mono">
                    {isService ? item.totalBytes.toLocaleString() : formatBytes(item.totalBytes)}
                  </td>
                  <td>
                    <div className="nt-share">
                      <span className="nt-share-bar">
                        <i style={{ width: `${Math.min(100, Math.round(item.share * 100))}%` }} />
                      </span>
                      <span className="nt-mono">{formatPct(item.share)}</span>
                    </div>
                  </td>
                </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
