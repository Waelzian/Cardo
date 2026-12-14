import { useMemo, useState } from "react";
import type { EChartsCoreOption } from "echarts/core";
import { EChartsView } from "@/shared/components/ui/EChartsView";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type {
  RealtimeTopIp,
  RealtimeTopRoute,
  RealtimeTrafficSummary,
} from "@/shared/api/types";
import { formatPercent, formatRate, STATUS_COLORS } from "./mapTheme";

type Tab = "routes" | "ips";

type StatusKey = "status2xx" | "status3xx" | "status4xx" | "status5xx";

type Bucket = { key: StatusKey; color: string; label: string; value: number };

type TooltipItem = { seriesName?: string; value?: number };

export function HudTelemetryPanel({
  summary,
  topRoutes,
  topIps,
}: {
  summary: RealtimeTrafficSummary;
  topRoutes: RealtimeTopRoute[];
  topIps: RealtimeTopIp[];
}) {
  const { t } = useI18n();
  const [tab, setTab] = useState<Tab>("routes");

  const buckets = useMemo<Bucket[]>(
    () =>
      STATUS_COLORS.map(({ key, color }) => ({
        key,
        color,
        label: t(`realtime.hud.${key}`),
        value: summary[key] ?? 0,
      })),
    [summary, t],
  );

  const total = buckets.reduce((sum, bucket) => sum + bucket.value, 0);

  const statusOption = useMemo<EChartsCoreOption>(
    () => ({
      animationDurationUpdate: 400,
      grid: { left: 0, right: 0, top: 3, bottom: 3 },
      tooltip: {
        trigger: "axis",
        axisPointer: { type: "shadow" },
        backgroundColor: "rgba(5, 10, 20, 0.92)",
        borderColor: "rgba(56, 189, 248, 0.32)",
        borderWidth: 1,
        padding: [6, 9],
        textStyle: { color: "#E8F2FA", fontSize: 11 },
        formatter: (params: unknown) => {
          const items = (Array.isArray(params) ? params : [params]) as TooltipItem[];
          const rows = items.map((item) => {
            const value = Number(item.value ?? 0);
            const share = total > 0 ? value / total : 0;
            return `${item.seriesName}: <strong>${formatRate(value)}</strong> · ${formatPercent(share)}`;
          });
          return rows.join("<br/>");
        },
      },
      xAxis: { type: "value", show: false, min: 0, max: total || 1 },
      yAxis: { type: "category", show: false, data: ["mix"] },
      series: buckets.map((bucket) => ({
        name: bucket.label,
        type: "bar",
        stack: "mix",
        barWidth: 12,
        itemStyle: { color: bucket.color, borderRadius: 2 },
        emphasis: { disabled: true },
        data: [bucket.value],
      })),
    }),
    [buckets, total],
  );

  return (
    <section className="rtm-hud rtm-hud--telemetry" aria-label={t("realtime.hud.status")}>
      <div className="rtm-hud__caption">
        <span>{t("realtime.hud.status")}</span>
        <span className="rtm-hud__total">{formatRate(total)}</span>
      </div>

      <EChartsView option={statusOption} height={18} label={t("realtime.hud.statusAria")} className="rtm-status-bar" />

      <ul className="rtm-status">
        {buckets.map((bucket) => (
          <li key={bucket.key}>
            <i className="rtm-status__dot" style={{ background: bucket.color }} aria-hidden="true" />
            <span className="rtm-status__label">{bucket.label}</span>
            <span className="rtm-status__value">{formatRate(bucket.value)}</span>
            <span className="rtm-status__pct">{formatPercent(total > 0 ? bucket.value / total : 0)}</span>
          </li>
        ))}
      </ul>

      <div className="rtm-tabs" role="group" aria-label={t("realtime.hud.rankAria")}>
        <button type="button" aria-pressed={tab === "routes"} onClick={() => setTab("routes")}>
          {t("realtime.hud.topRoutes")}
        </button>
        <button type="button" aria-pressed={tab === "ips"} onClick={() => setTab("ips")}>
          {t("realtime.hud.topIps")}
        </button>
      </div>

      {tab === "routes" ? (
        topRoutes.length === 0 ? (
          <p className="rtm-rank__empty">{t("realtime.hud.noRoutes")}</p>
        ) : (
          <ol className="rtm-rank">
            {topRoutes.map((route) => (
              <li key={`${route.path}|${route.gatewayId ?? route.gatewayLabel}`} className="rtm-rank__row">
                <div className="rtm-rank__id">
                  <span className="rtm-rank__name" title={route.path}>{route.path}</span>
                  <span className="rtm-rank__meta">{route.gatewayLabel}</span>
                </div>
                <div className="rtm-rank__stats">
                  <strong>{formatRate(route.qps)}</strong>
                  {route.blockedQps > 0 ? (
                    <span className="rtm-rank__blocked">
                      {t("realtime.hud.blockedBadge", { count: formatRate(route.blockedQps) })}
                    </span>
                  ) : null}
                </div>
              </li>
            ))}
          </ol>
        )
      ) : topIps.length === 0 ? (
        <p className="rtm-rank__empty">{t("realtime.hud.noIps")}</p>
      ) : (
        <ol className="rtm-rank">
          {topIps.map((ip) => (
            <li key={ip.ip} className="rtm-rank__row">
              <div className="rtm-rank__id">
                <span className="rtm-rank__name rtm-rank__name--mono" title={ip.ip}>{ip.ip}</span>
                <span className="rtm-rank__meta">
                  {ip.label}
                  {ip.isPrivate ? ` · ${t("realtime.feed.private")}` : ""}
                </span>
              </div>
              <div className="rtm-rank__stats">
                <strong>{formatRate(ip.qps)}</strong>
                {ip.blockedQps > 0 ? (
                  <span className="rtm-rank__blocked">
                    {t("realtime.hud.blockedBadge", { count: formatRate(ip.blockedQps) })}
                  </span>
                ) : null}
              </div>
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}
