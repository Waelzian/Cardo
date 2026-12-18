import type { ServerMetricSample } from "@/shared/api/types";

export type Tone = "normal" | "warning" | "danger";

export const percentTick = (value: number) => `${Math.round(value)}%`;

export const loadTick = (value: number) =>
  value >= 10 ? value.toFixed(0) : value.toFixed(1).replace(/\.0$/, "");

const BYTE_UNITS = ["B", "KB", "MB", "GB", "TB"];

export const byteTick = (value: number) => {
  if (value === 0) {
    return "0";
  }

  let size = value;
  let unit = 0;
  while (size >= 1024 && unit < BYTE_UNITS.length - 1) {
    size /= 1024;
    unit += 1;
  }

  const rounded = size >= 10 ? Math.round(size) : Number(size.toFixed(1));
  return `${rounded} ${BYTE_UNITS[unit]}`;
};

export function escapeHtml(value: string): string {
  return value.replace(/[&<>"']/g, (char) => `&#${char.charCodeAt(0)};`);
}

export function usageTone(value: number): Tone {
  if (value >= 90) {
    return "danger";
  }

  return value >= 75 ? "warning" : "normal";
}

export function medianCadence(times: number[]): number {
  const gaps = times
    .slice(1)
    .map((time, index) => time - times[index])
    .filter((gap) => gap > 0)
    .sort((a, b) => a - b);

  if (gaps.length === 0) {
    return 10;
  }

  return Math.max(1, Math.round(gaps[Math.floor(gaps.length / 2)] / 1000));
}

export function memoryPercent(sample: ServerMetricSample): number {
  return sample.memoryTotalBytes > 0
    ? (sample.memoryUsedBytes / sample.memoryTotalBytes) * 100
    : 0;
}
