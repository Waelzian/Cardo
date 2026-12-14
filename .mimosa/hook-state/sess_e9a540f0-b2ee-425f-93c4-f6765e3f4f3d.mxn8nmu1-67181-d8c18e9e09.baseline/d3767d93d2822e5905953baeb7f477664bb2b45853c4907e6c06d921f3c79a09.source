import type { EChartsCoreOption } from "echarts/core";
import type { MessageKey } from "@/shared/i18n/messages";
import type { RealtimeGatewayLoad, RealtimeTrafficArc } from "@/shared/api/types";
import { arcPointSize, arcWidth, escapeHtml, MAP_COLORS, reasonKey, formatRate } from "./mapTheme";

export type MapView = "world" | "china";
export type Translate = (key: MessageKey, vars?: Record<string, string | number>) => string;

interface ArcTooltipData {
  kind?: "arc";
  src?: string;
  dst?: string;
  count?: number;
  isAttack?: boolean;
  reason?: string | null;
  path?: string | null;
}

interface GatewayTooltipData {
  kind: "gateway";
  gatewayLabel: string;
  qps: number;
  blockedQps: number;
}

/** 网关脉冲点的直径随 QPS 对数增长，静默枢纽也保持可见。 */
function gatewaySize(value: unknown): number {
  const qps = Array.isArray(value) ? Number(value[2]) : 0;
  return Math.min(20, Math.max(8, 8 + Math.log2(Math.max(0, qps) + 1) * 1.8));
}

function tooltipFormatter(params: unknown, t: Translate): string {
  const item = Array.isArray(params) ? params[0] : params;
  const data = (item as { data?: ArcTooltipData | GatewayTooltipData } | undefined)?.data;
  if (!data) {
    return "";
  }

  if (data.kind === "gateway") {
    const lines = [
      `<strong>${escapeHtml(data.gatewayLabel)}</strong>`,
      t("realtime.hud.gatewayQps", { value: formatRate(data.qps) }),
    ];
    if (data.blockedQps > 0) {
      lines.push(t("realtime.hud.gatewayBlocked", { value: formatRate(data.blockedQps) }));
    }
    return lines.join("<br/>");
  }

  const lines = [
    `<strong>${escapeHtml(data.src ?? "")}</strong> → ${escapeHtml(data.dst ?? "")}`,
    t("realtime.arc.count", { count: data.count ?? 0 }),
  ];

  if (data.isAttack) {
    lines.push(t("realtime.arc.reason", { reason: t(reasonKey(data.reason ?? null)) }));
    if (data.path) {
      lines.push(t("realtime.arc.path", { path: escapeHtml(data.path) }));
    }
  }

  return lines.join("<br/>");
}

export function buildMapOption({
  view,
  narrow,
  arcs,
  gateways,
  showGateways,
  resetGeo,
  t,
}: {
  view: MapView;
  narrow: boolean;
  arcs: RealtimeTrafficArc[];
  gateways: RealtimeGatewayLoad[];
  showGateways: boolean;
  resetGeo: boolean;
  t: Translate;
}): EChartsCoreOption {
  const visible = arcs.filter((arc) => view === "world" || arc.srcIsCn);
  const normal = visible.filter((arc) => !arc.isAttack);
  const attacks = visible.filter((arc) => arc.isAttack);

  return {
    backgroundColor: "transparent",
    animationDurationUpdate: 700,
    animationEasingUpdate: "cubicOut",
    textStyle: {
      fontFamily: '"Geist Variable", "PingFang SC", "Microsoft YaHei", sans-serif',
    },
    tooltip: {
      trigger: "item",
      backgroundColor: "#101722",
      borderColor: MAP_COLORS.coast,
      borderWidth: 1,
      padding: [8, 10],
      textStyle: { color: MAP_COLORS.ink, fontSize: 12 },
      formatter: (params: unknown) => tooltipFormatter(params, t),
    },
    ...(resetGeo
      ? {
          geo: {
            map: view,
            roam: true,
            zoom: view === "china" ? (narrow ? 1.15 : 1.65) : (narrow ? 1.0 : 1.3),
            center: view === "china" ? [104, 35] : [12, 20],
            scaleLimit: { min: 0.8, max: 8 },
            itemStyle: {
              areaColor: MAP_COLORS.land,
              borderColor: MAP_COLORS.coast,
              borderWidth: 0.8,
              shadowColor: "rgba(56, 189, 248, 0.28)",
              shadowBlur: 12,
            },
            emphasis: {
              itemStyle: { areaColor: MAP_COLORS.landHover },
              label: { show: false },
            },
            select: { disabled: true },
            label: { show: false },
          },
        }
      : {}),
    series: [
      {
        id: "normal-traffic",
        type: "lines",
        coordinateSystem: "geo",
        zlevel: 1,
        effect: {
          show: true,
          period: 4,
          trailLength: 0.4,
          symbol: "arrow",
          symbolSize: 5,
          color: MAP_COLORS.normal,
        },
        lineStyle: {
          color: MAP_COLORS.normal,
          width: 1.1,
          opacity: 0.6,
          curveness: 0.18,
        },
        emphasis: { lineStyle: { opacity: 0.95 } },
        data: normal.map((arc) => ({
          name: arc.srcIp,
          value: arc.count,
          coords: [arc.srcCoords, arc.dstCoords],
          src: arc.srcLabel,
          dst: arc.dstLabel,
          count: arc.count,
          isAttack: false,
          lineStyle: { width: arcWidth(arc.count) },
        })),
      },
      {
        id: "attack-traffic",
        type: "lines",
        coordinateSystem: "geo",
        zlevel: 2,
        effect: {
          show: true,
          period: 2.4,
          trailLength: 0.55,
          symbol: "arrow",
          symbolSize: 6,
          color: MAP_COLORS.attack,
        },
        lineStyle: {
          color: MAP_COLORS.attack,
          width: 1.3,
          opacity: 0.9,
          curveness: 0.18,
        },
        emphasis: { lineStyle: { opacity: 1 } },
        data: attacks.map((arc) => ({
          name: arc.srcIp,
          value: arc.count,
          coords: [arc.srcCoords, arc.dstCoords],
          src: arc.srcLabel,
          dst: arc.dstLabel,
          count: arc.count,
          isAttack: true,
          reason: arc.rejectReason,
          path: arc.samplePath,
          lineStyle: { width: arcWidth(arc.count) + 0.6 },
        })),
      },
      {
        id: "attack-ripple",
        type: "effectScatter",
        coordinateSystem: "geo",
        zlevel: 3,
        rippleEffect: { scale: 4, brushType: "stroke", period: 3 },
        symbolSize: (value: unknown) => {
          const count = Array.isArray(value) ? Number(value[2]) : 1;
          return arcPointSize(count, true);
        },
        itemStyle: {
          color: MAP_COLORS.attack,
          shadowBlur: 12,
          shadowColor: "rgba(255, 59, 48, 0.45)",
        },
        data: attacks.map((arc) => ({
          name: arc.srcIp,
          value: [...arc.srcCoords, arc.count],
          src: arc.srcLabel,
          dst: arc.dstLabel,
          count: arc.count,
          isAttack: true,
          reason: arc.rejectReason,
          path: arc.samplePath,
        })),
      },
      {
        id: "gateway-hubs",
        type: "effectScatter",
        coordinateSystem: "geo",
        zlevel: 4,
        rippleEffect: { scale: 5, brushType: "stroke", period: 4 },
        symbolSize: gatewaySize,
        label: { show: false },
        data: (showGateways ? gateways : []).map((node) => {
          const busy = node.blockedQps > 0;
          return {
            name: node.label,
            value: [...node.coords, node.qps, node.blockedQps],
            kind: "gateway",
            gatewayLabel: node.label,
            qps: node.qps,
            blockedQps: node.blockedQps,
            itemStyle: {
              color: busy ? MAP_COLORS.gatewayBusy : MAP_COLORS.gateway,
              shadowBlur: 14,
              shadowColor: busy
                ? "rgba(245, 158, 11, 0.5)"
                : "rgba(52, 211, 153, 0.5)",
            },
          };
        }),
      },
    ],
  };
}
