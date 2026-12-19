import { useEffect, useRef } from "react";
import * as echarts from "echarts/core";
import type { EChartsCoreOption, EChartsType } from "echarts/core";
import { BarChart, GaugeChart, LineChart } from "echarts/charts";
import {
  GridComponent,
  LegendComponent,
  MarkLineComponent,
  TooltipComponent,
} from "echarts/components";
import { CanvasRenderer } from "echarts/renderers";
import { useTheme } from "@/shared/theme/theme";

echarts.use([
  BarChart,
  GaugeChart,
  LineChart,
  GridComponent,
  LegendComponent,
  MarkLineComponent,
  TooltipComponent,
  CanvasRenderer,
]);

type Props = {
  option: EChartsCoreOption;
  height: number;
  label: string;
  className?: string;
  /** 当系列结构或窗口标识变化时才整图重置；常规数据更新走增量合并避免闪烁和打断 Tooltip。 */
  resetKey?: string | number;
};

/**
 * 轻量 ECharts 容器：负责实例生命周期、容器尺寸变化与渲染器注册。
 * 常规刷新采用增量合并更新，仅在主题切换或 resetKey 变化时全量重置。
 */
export function EChartsView({ option, height, label, className, resetKey }: Props) {
  const theme = useTheme();
  const elementRef = useRef<HTMLDivElement>(null);
  const chartRef = useRef<EChartsType | null>(null);
  const lastResetRef = useRef<string | null>(null);

  useEffect(() => {
    const element = elementRef.current;
    if (!element) {
      return;
    }

    const chart = echarts.init(element, undefined, { renderer: "canvas" });
    chartRef.current = chart;
    lastResetRef.current = null;
    const observer = new ResizeObserver(() => chart.resize());
    observer.observe(element);

    return () => {
      observer.disconnect();
      chart.dispose();
      chartRef.current = null;
      lastResetRef.current = null;
    };
  }, []);

  useEffect(() => {
    const chart = chartRef.current;
    if (!chart) {
      return;
    }

    const currentResetKey = `${theme}::${resetKey ?? ""}`;
    const shouldReset = lastResetRef.current !== currentResetKey;
    chart.setOption(option, shouldReset ? { notMerge: true } : { notMerge: false, lazyUpdate: true });
    lastResetRef.current = currentResetKey;
  }, [option, theme, resetKey]);

  return (
    <div
      ref={elementRef}
      className={className ? `f-echart ${className}` : "f-echart"}
      style={{ blockSize: height }}
      role="img"
      aria-label={label}
    />
  );
}
