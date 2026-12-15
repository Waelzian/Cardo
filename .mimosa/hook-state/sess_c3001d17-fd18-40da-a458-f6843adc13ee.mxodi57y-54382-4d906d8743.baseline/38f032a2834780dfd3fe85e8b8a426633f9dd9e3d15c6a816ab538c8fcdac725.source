import { useEffect, useRef, useState } from "react";
import * as echarts from "echarts/core";
import type { EChartsType } from "echarts/core";
import { EffectScatterChart, LinesChart, MapChart } from "echarts/charts";
import { GeoComponent, TooltipComponent } from "echarts/components";
import { CanvasRenderer } from "echarts/renderers";
import type { RealtimeGatewayLoad, RealtimeTrafficArc } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { buildMapOption, type MapView } from "./mapOption";
import "./RealtimeMapPage.css";

echarts.use([MapChart, LinesChart, EffectScatterChart, GeoComponent, TooltipComponent, CanvasRenderer]);

type GeoJson = Parameters<typeof echarts.registerMap>[1];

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

export interface MapCanvasProps {
  view: MapView;
  arcs: RealtimeTrafficArc[];
  gateways?: RealtimeGatewayLoad[];
  showGateways?: boolean;
}

export default function MapCanvas({ view, arcs, gateways = [], showGateways = true }: MapCanvasProps) {
  const { t } = useI18n();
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

    const viewKey = `${view}:${narrow ? "n" : "w"}`;
    const resetGeo = lastViewRef.current !== viewKey;

    chart.setOption(
      buildMapOption({ view, narrow, arcs, gateways, showGateways, resetGeo, t }),
      { notMerge: resetGeo },
    );
    lastViewRef.current = viewKey;
  }, [arcs, gateways, showGateways, status, t, view, narrow]);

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
