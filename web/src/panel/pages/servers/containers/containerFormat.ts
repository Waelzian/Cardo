import type { StatusBadgeProps } from "@/shared/components/ui/Feedback";

export function containerStateLabel(state: string, lang: "zh" | "en"): string {
  const normalized = state.toLowerCase();
  if (lang === "en") {
    switch (normalized) {
      case "running": return "Running";
      case "exited": return "Exited";
      case "stopped": return "Stopped";
      case "paused": return "Paused";
      case "restarting": return "Restarting";
      case "created": return "Created";
      case "dead": return "Dead";
      default: return state || "Unknown";
    }
  }
  switch (normalized) {
    case "running": return "运行中";
    case "exited": return "已退出";
    case "stopped": return "已停止";
    case "paused": return "已暂停";
    case "restarting": return "重启中";
    case "created": return "已创建";
    case "dead": return "异常终止";
    default: return state || "未知";
  }
}

export function containerStateTone(state: string): StatusBadgeProps["tone"] {
  switch (state.toLowerCase()) {
    case "running": return "success";
    case "paused":
    case "restarting": return "warning";
    case "dead": return "danger";
    default: return "neutral";
  }
}

export function containerHealthLabel(health: string, lang: "zh" | "en"): string {
  const normalized = health.toLowerCase();
  if (lang === "en") {
    switch (normalized) {
      case "healthy": return "Healthy";
      case "unhealthy": return "Unhealthy";
      case "starting": return "Starting";
      default: return health;
    }
  }
  switch (normalized) {
    case "healthy": return "健康";
    case "unhealthy": return "不健康";
    case "starting": return "启动中";
    default: return health;
  }
}

export function containerHealthTone(health: string): StatusBadgeProps["tone"] {
  switch (health.toLowerCase()) {
    case "healthy": return "success";
    case "unhealthy": return "danger";
    case "starting": return "warning";
    default: return "neutral";
  }
}

export function protectionLabel(protection: string, lang: "zh" | "en"): string {
  const normalized = protection.toLowerCase();
  if (lang === "en") {
    switch (normalized) {
      case "public": return "Public";
      case "bearer": return "Token auth";
      case "api_key": return "API Key";
      case "oidc": return "SSO";
      default: return protection;
    }
  }
  switch (normalized) {
    case "public": return "公开访问";
    case "bearer": return "令牌认证";
    case "api_key": return "API 密钥";
    case "oidc": return "统一登录";
    default: return protection;
  }
}

export function processStateLabel(state: string, lang: "zh" | "en"): string {
  const code = state.trim().toUpperCase().slice(0, 1);
  if (lang === "en") {
    switch (code) {
      case "R": return "Running";
      case "S": return "Sleeping";
      case "D": return "I/O wait";
      case "Z": return "Zombie";
      case "T": return "Stopped";
      case "I": return "Idle";
      default: return state || "—";
    }
  }
  switch (code) {
    case "R": return "运行";
    case "S": return "休眠";
    case "D": return "等待 IO";
    case "Z": return "僵尸";
    case "T": return "已暂停";
    case "I": return "空闲";
    default: return state || "—";
  }
}
