import { useMemo } from "react";
import { useTheme } from "@/shared/theme/theme";

/**
 * 图表需要的颜色。ECharts 用 canvas 绘制，读不到 CSS 变量，
 * 因此在主题切换时从 `--c-*` 令牌取值后传入 option。
 */
export type ChartPalette = {
  accent: string;
  accentSoft: string;
  ink: string;
  muted: string;
  border: string;
  grid: string;
  surface: string;
  canvas: string;
  ok: string;
  warning: string;
  danger: string;
};

const DAY_FALLBACK: ChartPalette = {
  accent: "#0969da",
  accentSoft: "rgb(9 105 218 / 8%)",
  ink: "#0f141c",
  muted: "#5b6777",
  border: "#d2d8e0",
  grid: "#e3e8ee",
  surface: "#ffffff",
  canvas: "#f5f7fa",
  ok: "#1a7f37",
  warning: "#d29922",
  danger: "#cf222e",
};

const NIGHT_FALLBACK: ChartPalette = {
  accent: "#38bdf8",
  accentSoft: "rgb(56 189 248 / 12%)",
  ink: "#e6f0fa",
  muted: "#7c94b5",
  border: "#1e3252",
  grid: "#16263e",
  surface: "#0f1a2b",
  canvas: "#09101c",
  ok: "#10b981",
  warning: "#f59e0b",
  danger: "#f43f5e",
};

export function readChartPalette(): ChartPalette {
  const fallback = document.documentElement.dataset.theme === "night"
    ? NIGHT_FALLBACK
    : DAY_FALLBACK;
  const style = getComputedStyle(document.documentElement);
  const read = (name: string, value: string) => style.getPropertyValue(name).trim() || value;

  return {
    accent: read("--c-accent", fallback.accent),
    accentSoft: read("--c-accent-subtle", fallback.accentSoft),
    ink: read("--c-ink", fallback.ink),
    muted: read("--c-muted", fallback.muted),
    border: read("--c-border", fallback.border),
    grid: read("--c-border-subtle", fallback.grid),
    surface: read("--c-surface", fallback.surface),
    canvas: read("--c-canvas", fallback.canvas),
    ok: read("--c-ok-dot", fallback.ok),
    warning: read("--c-warn-dot", fallback.warning),
    danger: read("--c-err-dot", fallback.danger),
  };
}

/** 令牌随主题切换，因此订阅主题后重新取值。 */
export function useChartPalette(): ChartPalette {
  const theme = useTheme();
  return useMemo(() => readChartPalette(), [theme]);
}

/** 把令牌色转成带透明度的 rgba，用于面积渐变。 */
export function colorWithAlpha(color: string, alpha: number): string {
  const value = color.trim();

  if (value.startsWith("#")) {
    const hex = value.slice(1);
    const full = hex.length === 3
      ? hex.split("").map((char) => char + char).join("")
      : hex.slice(0, 6);
    const parsed = Number.parseInt(full, 16);

    if (Number.isFinite(parsed)) {
      return `rgba(${(parsed >> 16) & 255}, ${(parsed >> 8) & 255}, ${parsed & 255}, ${alpha})`;
    }
  }

  const match = value.match(/^rgba?\(([^)]+)\)$/i);
  if (match) {
    const parts = match[1].split(/[,\s/]+/).filter(Boolean);
    return `rgba(${parts[0]}, ${parts[1]}, ${parts[2]}, ${alpha})`;
  }

  return value;
}
