import type { MessageKey } from "@/shared/i18n/messages";
import type { Server, ServerDiskUsage } from "@/shared/api/types";

const UNITS = ["B", "KB", "MB", "GB", "TB", "PB"];

export function formatBytes(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value) || value < 0) {
    return "—";
  }

  let size = value;
  let unit = 0;
  while (size >= 1024 && unit < UNITS.length - 1) {
    size /= 1024;
    unit += 1;
  }

  const digits = size >= 100 || unit === 0 ? 0 : size >= 10 ? 1 : 2;
  return `${size.toFixed(digits)} ${UNITS[unit]}`;
}

export function formatRate(bytesPerSecond: number | null | undefined): string {
  return `${formatBytes(bytesPerSecond)}/s`;
}

export function formatPercent(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return "—";
  }

  return `${Math.round(Math.max(0, Math.min(100, value)))}%`;
}

export function diskPercent(disk: ServerDiskUsage): number {
  return disk.totalBytes <= 0 ? 0 : (disk.usedBytes / disk.totalBytes) * 100;
}

export function isOnline(server: Server | null | undefined): boolean {
  const status = server?.agent?.status;
  return status === "online" || status === "degraded";
}

/** 推荐初始审批动作：停止类与信号类动作默认需要双人审批。 */
export const RECOMMENDED_APPROVALS = ["service.stop", "container.stop", "process.signal"] as const;

/** 与服务端 `ServerActions.All` 保持一致。 */
export const SERVER_ACTIONS = [
  "service.start",
  "service.stop",
  "service.restart",
  "service.reload",
  "service.enable",
  "service.disable",
  "container.start",
  "container.stop",
  "container.restart",
  "process.signal",
  "host.sync_inventory",
] as const;

/** process.signal 参数；与服务端 AllowedSignals 一致。 */
export const PROCESS_SIGNALS = ["SIGTERM", "SIGKILL", "SIGHUP", "SIGINT"] as const;

const ACTION_KEYS: Record<string, MessageKey> = {
  "service.start": "servers.action.service.start",
  "service.stop": "servers.action.service.stop",
  "service.restart": "servers.action.service.restart",
  "service.reload": "servers.action.service.reload",
  "service.enable": "servers.action.service.enable",
  "service.disable": "servers.action.service.disable",
  "container.start": "servers.action.container.start",
  "container.stop": "servers.action.container.stop",
  "container.restart": "servers.action.container.restart",
  "process.signal": "servers.action.process.signal",
  "host.sync_inventory": "servers.action.host.sync_inventory",
};

export function actionKey(action: string): MessageKey {
  return ACTION_KEYS[action] ?? "servers.ops.action";
}

const COMMAND_STATUS_KEYS: Record<string, MessageKey> = {
  pending_approval: "servers.ops.status.pending_approval",
  queued: "servers.ops.status.queued",
  running: "servers.ops.status.running",
  succeeded: "servers.ops.status.succeeded",
  failed: "servers.ops.status.failed",
  rejected: "servers.ops.status.rejected",
  partial: "servers.ops.status.partial",
};

export function commandStatusKey(status: string): MessageKey {
  return COMMAND_STATUS_KEYS[status] ?? "servers.ops.status.queued";
}

export function commandStatusTone(status: string): "neutral" | "success" | "warning" | "danger" | "info" {
  switch (status) {
    case "succeeded":
      return "success";
    case "running":
    case "queued":
      return "info";
    case "pending_approval":
      return "warning";
    case "failed":
    case "rejected":
      return "danger";
    case "partial":
      return "warning";
    default:
      return "neutral";
  }
}

const TRANSFER_DIRECTION_KEYS: Record<string, MessageKey> = {
  upload: "servers.files.direction.upload",
  download: "servers.files.direction.download",
  operation: "servers.files.direction.operation",
};

export function transferDirectionKey(direction: string): MessageKey {
  return TRANSFER_DIRECTION_KEYS[direction] ?? "servers.files.direction.operation";
}

const TRANSFER_STATUS_KEYS: Record<string, MessageKey> = {
  pending: "servers.files.transferStatus.pending",
  succeeded: "servers.files.transferStatus.succeeded",
  failed: "servers.files.transferStatus.failed",
};

export function transferStatusKey(status: string): MessageKey {
  return TRANSFER_STATUS_KEYS[status] ?? "servers.files.transferStatus.pending";
}

export function transferStatusTone(status: string): "neutral" | "success" | "warning" | "danger" | "info" {
  switch (status) {
    case "succeeded":
      return "success";
    case "pending":
      return "info";
    case "failed":
      return "danger";
    default:
      return "neutral";
  }
}

export function splitLines(value: string): string[] {
  return value
    .split(/\r?\n/)
    .map((item) => item.trim())
    .filter(Boolean);
}

export function splitCommas(value: string): string[] {
  return value
    .split(",")
    .map((item) => item.trim())
    .filter(Boolean);
}
