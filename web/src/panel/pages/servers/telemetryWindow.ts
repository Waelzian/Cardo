import type { MessageKey } from "@/shared/i18n/messages";

export type TelemetryWindowKey = "live" | "10m" | "30m" | "1h" | "6h" | "24h";

export type TelemetryWindowOption = {
  key: TelemetryWindowKey;
  labelKey: MessageKey;
  minutes: number;
};

export const TELEMETRY_WINDOWS: readonly TelemetryWindowOption[] = [
  { key: "live", labelKey: "servers.telemetry.window.live", minutes: 5 },
  { key: "10m", labelKey: "servers.telemetry.window.10m", minutes: 10 },
  { key: "30m", labelKey: "servers.telemetry.window.30m", minutes: 30 },
  { key: "1h", labelKey: "servers.telemetry.window.1h", minutes: 60 },
  { key: "6h", labelKey: "servers.telemetry.window.6h", minutes: 360 },
  { key: "24h", labelKey: "servers.telemetry.window.24h", minutes: 1440 },
];

const STORAGE_KEY = "cardo.servers.telemetry.window";

export function readTelemetryWindow(): TelemetryWindowKey {
  try {
    const stored = window.localStorage.getItem(STORAGE_KEY);
    if (TELEMETRY_WINDOWS.some((option) => option.key === stored)) {
      return stored as TelemetryWindowKey;
    }
  } catch {
    // 私密上下文可能禁用存储，回落到默认窗口。
  }

  return "10m";
}

export function writeTelemetryWindow(key: TelemetryWindowKey): void {
  try {
    window.localStorage.setItem(STORAGE_KEY, key);
  } catch {
    // 存储不可用时只保留当前会话选择。
  }
}

export function telemetryWindowMinutes(key: TelemetryWindowKey): number {
  return TELEMETRY_WINDOWS.find((option) => option.key === key)?.minutes ?? 10;
}
