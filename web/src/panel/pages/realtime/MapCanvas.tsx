import { useEffect, useRef, useState } from "react";
import * as echarts from "echarts/core";
import type { EChartsCoreOption, EChartsType } from "echarts/core";
import { EffectScatterChart, LinesChart, MapChart } from "echarts/charts";
import { GeoComponent, TooltipComponent } from "echarts/components";
import { CanvasRenderer } from "echarts/renderers";
import type { RealtimeTrafficArc } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  arcPointSize,
  arcWidth,
  escapeHtml,
  MAP_COLORS,
  reasonKey,
} from "./mapTheme";
import "./RealtimeMapPage.css";

echarts.use([MapChart, LinesChart, EffectScatterChart, GeoComponent, TooltipComponent, CanvasRenderer]);

type GeoJson = Parameters<typeof echarts.registerMap>[1];
type MapView = "world" | "china";

const mapSources: Record<MapView, string> = {
  world: "/geo/world.json",
  china: "/geo/china.json",
};

const mapCache = new Map<MapView, GeoJson>();

async function loadMap(view: MapView): Promise<GeoJson> {
  const cached = mapCache.get(view);
  if (cached) {
    return cached;
  }

  const response = await fetch(mapSources[view]);
  if (!response.ok) {
    throw new Error(`map ${view}: ${response.status}`);
  }

  const json = (await response.json()) as GeoJson;
  mapCache.set(view, json);
  echarts.registerMap(view, json);
  return json;
}

interface ArcTooltipData {
  src?: string;
  dst?: string;
  count?: number;
  isAttack?: boolean;
  reason?: string | null;
  path?: string | null;
}

export default function MapCanvas({ view, arcs }: { view: MapView; arcs: RealtimeTrafficArc[] }) {
  const { t, lang } = useI18n();
  const containerRef = useRef<HTMLDivElement>(null);
  const chartRef = useRef<EChartsType | null>(null);
  const lastViewRef = useRef<string>("");
  const [status, setStatus] = useState<"loading" | "ready" | "failed">("loading");
  const [narrow, setNarrow] = useState(() => window.innerWidth < 720);

  useEffect(() => {
    const onResize = () => setNarrow(window.innerWidth < 720);
    window.addEventListener("resize", onResize);
    return () => window.removeEventListener("resize", onResize);
  }, []);

  useEffect(() => {
    const element = containerRef.current;
    if (!element) {
      return;
    }

    const chart = echarts.init(element, undefined, { renderer: "canvas" });
    chartRef.current = chart;

    const observer = new ResizeObserver(() => chart.resize());
    observer.observe(element);

    return () => {
      observer.disconnect();
      chart.dispose();
      chartRef.current = null;
    };
  }, []);

  useEffect(() => {
    let cancelled = false;

    Promise.all([loadMap("world"), loadMap("china")])
      .then(() => {
        if (!cancelled) {
          setStatus("ready");
        }
      })
      .catch(() => {
        if (!cancelled) {
          setStatus("failed");
        }
      });

    return () => {
      cancelled = true;
    };
  }, []);

  useEffect(() => {
    const chart = chartRef.current;
    if (!chart || status !== "ready") {
      return;
    }

    const map = view;
    const viewKey = `${map}:${narrow ? "n" : "w"}`;
    const isViewChange = lastViewRef.current !== viewKey;
    const visible = arcs.filter((arc) => map === "world" || arc.srcIsCn);
    const normal = visible.filter((arc) => !arc.isAttack);
    const attacks = visible.filter((arc) => arc.isAttack);

    const option: EChartsCoreOption = {
      backgroundColor: "transparent",
      animationDurationUpdate: 700,
      animationEasingUpdate: "cubicOut",
      textStyle: {
        fontFamily: '"Geist Variable", "PingFang SC", "Microsoft YaHei", sans-serif',
      },
      tooltip: {
        trigger: "item",
        backgroundColor: "#101722",
        borderColor: MAP_COLORS.border,
        borderWidth: 1,
        padding: [8, 10],
        textStyle: { color: MAP_COLORS.ink, fontSize: 12 },
        formatter: (params: unknown) => {
          const item = Array.isArray(params) ? params[0] : params;
          const data = (item as { data?: ArcTooltipData } | undefined)?.data;
          if (!data) {
            return "";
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
        },
      },
      ...(isViewChange
        ? {
            geo: {
              map,
              roam: true,
              zoom: map === "china" ? (narrow ? 1.15 : 1.65) : (narrow ? 1.0 : 1.3),
              center: map === "china" ? [104, 35] : [12, 20],
              scaleLimit: { min: 0.8, max: 8 },
              itemStyle: {
                areaColor: MAP_COLORS.land,
                borderColor: MAP_COLORS.border,
                borderWidth: 0.6,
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
            trailLength: 0.35,
            symbol: "arrow",
            symbolSize: 4,
            color: MAP_COLORS.normal,
          },
          lineStyle: {
            color: MAP_COLORS.normal,
            width: 1,
            opacity: 0.55,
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
            trailLength: 0.45,
            symbol: "arrow",
            symbolSize: 5,
            color: MAP_COLORS.attack,
          },
          lineStyle: {
            color: MAP_COLORS.attack,
            width: 1.2,
            opacity: 0.85,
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
      ],
    };

    chart.setOption(option, { notMerge: isViewChange });
    lastViewRef.current = viewKey;
  }, [arcs, lang, narrow, status, t, view]);

  return (
    <div className="rtm-map" role="img" aria-label={t("realtime.aria.map")}>
      <div ref={containerRef} className="rtm-map__canvas" />
      {status === "loading" ? (
        <p className="rtm-map__state" role="status">{t("realtime.map.loading")}</p>
      ) : null}
      {status === "failed" ? (
        <p className="rtm-map__state rtm-map__state--error" role="alert">
          {t("realtime.map.failed")}
        </p>
      ) : null}
    </div>
  );
}
