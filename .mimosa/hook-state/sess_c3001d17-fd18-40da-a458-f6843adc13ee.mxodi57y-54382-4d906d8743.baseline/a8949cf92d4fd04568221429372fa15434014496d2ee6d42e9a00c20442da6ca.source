import type { MessageKey } from "@/shared/i18n/messages";

export const ALERT_METRICS: { key: string; labelKey: MessageKey; unit: string }[] = [
  { key: "cpu.used_percent", labelKey: "alert.metric.cpu", unit: "%" },
  { key: "memory.used_bytes", labelKey: "alert.metric.memoryUsed", unit: "B" },
  { key: "memory.available_bytes", labelKey: "alert.metric.memoryAvailable", unit: "B" },
  { key: "swap.used_bytes", labelKey: "alert.metric.swapUsed", unit: "B" },
  { key: "load.1m", labelKey: "alert.metric.load1", unit: "" },
  { key: "load.5m", labelKey: "alert.metric.load5", unit: "" },
  { key: "load.15m", labelKey: "alert.metric.load15", unit: "" },
  { key: "network.rx_bytes", labelKey: "alert.metric.networkRx", unit: "B/s" },
  { key: "network.tx_bytes", labelKey: "alert.metric.networkTx", unit: "B/s" },
  { key: "disk.used_percent", labelKey: "alert.metric.diskUsed", unit: "%" },
  { key: "process.count", labelKey: "alert.metric.processCount", unit: "" },
];

export const ALERT_COMPARATORS: { key: string; labelKey: MessageKey; symbol: string }[] = [
  { key: "gt", labelKey: "alert.comparator.gt", symbol: ">" },
  { key: "ge", labelKey: "alert.comparator.ge", symbol: "≥" },
  { key: "lt", labelKey: "alert.comparator.lt", symbol: "<" },
  { key: "le", labelKey: "alert.comparator.le", symbol: "≤" },
];

export function metricLabel(key: string): MessageKey | null {
  return ALERT_METRICS.find((item) => item.key === key)?.labelKey ?? null;
}

export function metricUnit(key: string): string {
  return ALERT_METRICS.find((item) => item.key === key)?.unit ?? "";
}

export function comparatorSymbol(key: string): string {
  return ALERT_COMPARATORS.find((item) => item.key === key)?.symbol ?? key;
}
