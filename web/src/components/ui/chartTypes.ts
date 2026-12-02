export type ChartSeries = {
  id: string;
  label: string;
  values: readonly number[];
  tone?: "accent" | "ink" | "muted";
  dashed?: boolean;
  fill?: boolean;
  format: (value: number) => string;
};

export type TimeSeriesChartProps = {
  times: readonly number[];
  series: readonly ChartSeries[];
  /** 固定量程（如 0–100%）或按数据自动取整。 */
  domain?: readonly [number, number] | "auto";
  height?: number;
  ariaLabel: string;
  axisLabels: readonly [string, string, string];
  formatTime: (time: number) => string;
  formatTick: (value: number) => string;
  /** 覆盖自动刻度，通常与固定量程一起使用。 */
  ticks?: readonly number[];
  /** 固定横轴范围；缺省时使用首尾采样点。 */
  timeDomain?: readonly [number, number];
  /** 超过该毫秒间隔的数据点之间断开折线。 */
  maxGapMs?: number;
  /** 参考线，例如负载图的 CPU 核心数；仅用于标注，不扩大量程。 */
  reference?: { value: number; label: string };
};
