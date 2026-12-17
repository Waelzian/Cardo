import { queryString, request } from "@/shared/api/http";
import type {
  ServerCommand,
  ServerCommandSummary,
  ServerContainerLogs,
  ServerInventory,
  AlertEventListResponse,
  AlertRule,
  AlertRulePayload,
  CreateServerTaskPayload,
  ServerTask,
  ServerTaskListResponse,
} from "@/shared/api/types";
import { createIdempotencyKey, serverPath } from "./shared";

export const serversOperationsApi = {
  inventory: (id: string) => request<ServerInventory>(serverPath(id, "/inventory")),
  refreshInventory: (id: string) =>
    request<{ requestId: string }>(serverPath(id, "/inventory/refresh"), { method: "POST" }),
  containerLogs: (id: string, containerId: string, tail = 200) =>
    request<ServerContainerLogs>(
      serverPath(id, `/containers/${encodeURIComponent(containerId)}/logs${queryString({ tail })}`),
    ),

  commands: (id: string, limit = 50, cursor?: string) =>
    request<{ items: ServerCommandSummary[]; nextCursor: string | null }>(
      serverPath(id, `/commands${queryString({ limit, cursor })}`),
    ),
  command: (id: string, commandId: string) =>
    request<ServerCommand>(serverPath(id, `/commands/${commandId}`)),
  createCommand: (
    id: string,
    action: string,
    target: string,
    reason: string | null,
    parametersJson: string | null = null,
    idempotencyKey?: string,
  ) =>
    request<ServerCommand>(serverPath(id, "/commands"), {
      method: "POST",
      headers: { "Idempotency-Key": idempotencyKey ?? createIdempotencyKey() },
      body: JSON.stringify({ action, target, reason, parametersJson }),
    }, { timeoutMs: 120_000 }),
  approveCommand: (id: string, commandId: string) =>
    request<ServerCommand>(serverPath(id, `/commands/${commandId}/approve`), { method: "POST" }),
  rejectCommand: (id: string, commandId: string, reason: string | null) =>
    request<ServerCommand>(serverPath(id, `/commands/${commandId}/reject`), {
      method: "POST",
      body: JSON.stringify({ reason }),
    }),
  cancelCommand: (id: string, commandId: string) =>
    request<ServerCommand>(serverPath(id, `/commands/${commandId}/cancel`), { method: "POST" }),
  deleteCommand: (id: string, commandId: string) =>
    request<void>(serverPath(id, `/commands/${commandId}`), { method: "DELETE" }),

  tasks: (limit = 50, cursor?: string) =>
    request<ServerTaskListResponse>(`/api/servers/tasks${queryString({ limit, cursor })}`),
  task: (taskId: string) => request<ServerTask>(`/api/servers/tasks/${taskId}`),
  createTask: (payload: CreateServerTaskPayload, idempotencyKey?: string) =>
    request<ServerTask>("/api/servers/tasks", {
      method: "POST",
      headers: { "Idempotency-Key": idempotencyKey ?? createIdempotencyKey() },
      body: JSON.stringify(payload),
    }, { timeoutMs: 120_000 }),
  approveTask: (taskId: string) =>
    request<ServerTask>(`/api/servers/tasks/${taskId}/approve`, { method: "POST" }, { timeoutMs: 120_000 }),
  rejectTask: (taskId: string, reason: string | null) =>
    request<ServerTask>(`/api/servers/tasks/${taskId}/reject`, {
      method: "POST",
      body: JSON.stringify({ reason }),
    }, { timeoutMs: 120_000 }),
  retryFailedTask: (taskId: string, idempotencyKey?: string) =>
    request<ServerTask>(`/api/servers/tasks/${taskId}/retry-failed`, {
      method: "POST",
      headers: { "Idempotency-Key": idempotencyKey ?? createIdempotencyKey() },
    }, { timeoutMs: 120_000 }),
  cancelTask: (taskId: string) =>
    request<ServerTask>(`/api/servers/tasks/${taskId}/cancel`, { method: "POST" }, { timeoutMs: 120_000 }),

  alertRules: () => request<AlertRule[]>("/api/servers/alert-rules"),
  createAlertRule: (payload: AlertRulePayload) =>
    request<AlertRule>("/api/servers/alert-rules", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  updateAlertRule: (id: string, payload: AlertRulePayload) =>
    request<AlertRule>(`/api/servers/alert-rules/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  deleteAlertRule: (id: string) =>
    request<void>(`/api/servers/alert-rules/${id}`, { method: "DELETE" }),
  alertEvents: (state?: string, limit = 100, cursor?: string) =>
    request<AlertEventListResponse>(
      `/api/servers/alert-events${queryString({ state, limit, cursor })}`,
    ),
};
