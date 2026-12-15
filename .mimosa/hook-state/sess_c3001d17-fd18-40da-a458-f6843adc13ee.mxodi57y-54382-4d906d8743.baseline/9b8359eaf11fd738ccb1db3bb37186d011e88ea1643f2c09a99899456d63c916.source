import { ApiError, parseErrorBody, queryString, request, requestStepUp, requestText } from "@/shared/api/http";
import type {
  Server,
  ServerAgentCertificate,
  ServerCommand,
  ServerCommandSummary,
  ServerDefaults,
  ServerContainerLogs,
  ServerEnrollmentToken,
  ServerFileContent,
  ServerFileList,
  ServerFileOpResult,
  SaveServerFileResponse,
  ServerFileTransfer,
  ServerInventory,
  ServerListResponse,
  ServerMetricSample,
  AgentRelease,
  AgentUpdateJob,
  AgentUpdateJobListResponse,
  AgentUpdateJobPayload,
  AlertEventListResponse,
  AlertRule,
  AlertRulePayload,
  CreateServerTaskPayload,
  ServerPayload,
  ServerSummary,
  ServerTask,
  ServerTaskListResponse,
  ServerTelemetry,
  TerminalSession,
  TerminalTicket,
  UpdateServerPayload,
} from "@/shared/api/types";

const REQUESTED_WITH = "cardo-console";

function serverPath(id: string, suffix = ""): string {
  return `/api/servers/${id}${suffix}`;
}

export interface ServerListParams extends Record<string, string | number | boolean | null | undefined> {
  limit?: number;
  cursor?: string;
  status?: string;
  tag?: string;
  q?: string;
}

export const serversApi = {
  list: (params: ServerListParams = {}) =>
    request<ServerListResponse>(`/api/servers${queryString(params)}`),
  summary: () => request<ServerSummary>("/api/servers/summary"),
  defaults: () => request<ServerDefaults>("/api/servers/defaults"),
  /** 选择器/名称解析需要完整列表：按 100 条一页翻到结束。 */
  listAll: async (params: ServerListParams = {}) => {
    const items: Server[] = [];
    let cursor: string | undefined;

    do {
      const page = await request<ServerListResponse>(
        `/api/servers${queryString({ ...params, limit: 100, cursor })}`,
      );
      items.push(...page.items);
      cursor = page.nextCursor ?? undefined;
    } while (cursor);

    return items;
  },
  get: (id: string) => request<Server>(serverPath(id)),
  create: (payload: ServerPayload) =>
    request<Server>("/api/servers", { method: "POST", body: JSON.stringify(payload) }),
  update: (id: string, payload: UpdateServerPayload) =>
    request<Server>(serverPath(id), { method: "PUT", body: JSON.stringify(payload) }),
  remove: (id: string) => request<void>(serverPath(id), { method: "DELETE" }),
  telemetry: (id: string, window = "10m") =>
    request<ServerTelemetry>(serverPath(id, `/telemetry${queryString({ window })}`)),
  telemetryLive: (id: string) =>
    request<ServerMetricSample[]>(serverPath(id, "/telemetry/live")),
  certificate: (id: string) =>
    request<ServerAgentCertificate | null>(serverPath(id, "/agent/certificate")),
  createEnrollmentToken: (id: string) =>
    request<ServerEnrollmentToken>(serverPath(id, "/enrollment-tokens"), { method: "POST" }),
  revokeAgent: (id: string) =>
    request<void>(serverPath(id, "/agent/revoke"), { method: "POST" }),

  files: {
    list: (id: string, path?: string) =>
      request<ServerFileList>(serverPath(id, `/files${queryString({ path })}`)),
    downloadUrl: (id: string, path: string) =>
      serverPath(id, `/files/download${queryString({ path })}`),
    upload: (id: string, path: string, file: File, overwrite = false) =>
      uploadFile(
        serverPath(id, `${overwrite ? "/files/overwrite" : "/files/upload"}${queryString({ path })}`),
        file,
      ),
    uploadWithProgress: (
      id: string,
      path: string,
      file: File,
      overwrite: boolean,
      onProgress: (ratio: number) => void,
    ) =>
      uploadFileWithProgress(
        serverPath(id, `${overwrite ? "/files/overwrite" : "/files/upload"}${queryString({ path })}`),
        file,
        onProgress,
      ),
    transfers: (id: string, limit = 100, cursor?: string) =>
      request<{ items: ServerFileTransfer[]; nextCursor: string | null }>(
        serverPath(id, `/transfers${queryString({ limit, cursor })}`),
      ),
    deleteTransfer: (id: string, transferId: string) =>
      request<void>(serverPath(id, `/transfers/${transferId}`), { method: "DELETE" }),
    mkdir: (id: string, path: string) =>
      request<ServerFileOpResult>(serverPath(id, "/files/mkdir"), {
        method: "POST",
        body: JSON.stringify({ path, destination: null, recursive: false }),
      }),
    rename: (id: string, path: string, destination: string) =>
      request<ServerFileOpResult>(serverPath(id, "/files/rename"), {
        method: "POST",
        body: JSON.stringify({ path, destination, recursive: false }),
      }),
    remove: (id: string, path: string, recursive: boolean) =>
      request<ServerFileOpResult>(serverPath(id, "/files/delete"), {
        method: "POST",
        body: JSON.stringify({ path, destination: null, recursive }),
      }),
    batchDelete: (id: string, paths: string[], recursive: boolean) =>
      request<ServerFileOpResult>(serverPath(id, "/files/batch/delete"), {
        method: "POST",
        body: JSON.stringify({ paths, recursive }),
      }),
    batchMove: (id: string, paths: string[], destination: string) =>
      request<ServerFileOpResult>(serverPath(id, "/files/batch/move"), {
        method: "POST",
        body: JSON.stringify({ paths, destination }),
      }),
    chmod: (id: string, paths: string[], mode: number, recursive: boolean) =>
      request<ServerFileOpResult>(serverPath(id, "/files/chmod"), {
        method: "POST",
        body: JSON.stringify({ paths, mode, recursive }),
      }),
    compress: (id: string, paths: string[], destination: string, format: string | null) =>
      request<ServerFileOpResult>(serverPath(id, "/files/compress"), {
        method: "POST",
        body: JSON.stringify({ paths, destination, format }),
      }),
    extract: (id: string, path: string, destination: string | null, format: string | null) =>
      request<ServerFileOpResult>(serverPath(id, "/files/extract"), {
        method: "POST",
        body: JSON.stringify({ path, destination, format }),
      }),
    readContent: (id: string, path: string) =>
      request<ServerFileContent>(serverPath(id, `/files/content${queryString({ path })}`)),
    saveContent: (id: string, path: string, content: string, expectedSha256: string | null) =>
      request<SaveServerFileResponse>(serverPath(id, "/files/content"), {
        method: "PUT",
        body: JSON.stringify({ path, content, expectedSha256 }),
      }),
  },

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
  ) =>
    request<ServerCommand>(serverPath(id, "/commands"), {
      method: "POST",
      headers: { "Idempotency-Key": createIdempotencyKey() },
      body: JSON.stringify({ action, target, reason, parametersJson }),
    }),
  approveCommand: (id: string, commandId: string) =>
    request<ServerCommand>(serverPath(id, `/commands/${commandId}/approve`), { method: "POST" }),
  rejectCommand: (id: string, commandId: string, reason: string | null) =>
    request<ServerCommand>(serverPath(id, `/commands/${commandId}/reject`), {
      method: "POST",
      body: JSON.stringify({ reason }),
    }),
  deleteCommand: (id: string, commandId: string) =>
    request<void>(serverPath(id, `/commands/${commandId}`), { method: "DELETE" }),

  tasks: (limit = 50, cursor?: string) =>
    request<ServerTaskListResponse>(`/api/servers/tasks${queryString({ limit, cursor })}`),
  task: (taskId: string) => request<ServerTask>(`/api/servers/tasks/${taskId}`),
  createTask: (payload: CreateServerTaskPayload) =>
    request<ServerTask>("/api/servers/tasks", {
      method: "POST",
      headers: { "Idempotency-Key": createIdempotencyKey() },
      body: JSON.stringify(payload),
    }),
  approveTask: (taskId: string) =>
    request<ServerTask>(`/api/servers/tasks/${taskId}/approve`, { method: "POST" }),
  rejectTask: (taskId: string, reason: string | null) =>
    request<ServerTask>(`/api/servers/tasks/${taskId}/reject`, {
      method: "POST",
      body: JSON.stringify({ reason }),
    }),
  retryFailedTask: (taskId: string) =>
    request<ServerTask>(`/api/servers/tasks/${taskId}/retry-failed`, {
      method: "POST",
      headers: { "Idempotency-Key": createIdempotencyKey() },
    }),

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

  agentReleases: () => request<AgentRelease[]>("/api/servers/agent-releases"),
  uploadAgentRelease: (version: string, platform: string, arch: string, file: File) => {
    const form = new FormData();
    form.set("version", version);
    form.set("platform", platform);
    form.set("arch", arch);
    form.set("file", file);
    return request<AgentRelease>(
      "/api/servers/agent-releases",
      { method: "POST", body: form },
      // 发行包最大 200MB，不能沿用默认 20s 超时。
      { timeoutMs: 30 * 60_000 },
    );
  },
  deleteAgentRelease: (id: string) =>
    request<void>(`/api/servers/agent-releases/${id}`, { method: "DELETE" }),
  agentUpdateJobs: (limit = 50, cursor?: string) =>
    request<AgentUpdateJobListResponse>(
      `/api/servers/agent-update-jobs${queryString({ limit, cursor })}`,
    ),
  agentUpdateJob: (id: string) =>
    request<AgentUpdateJob>(`/api/servers/agent-update-jobs/${id}`),
  resumeAgentUpdateJob: (id: string) =>
    request<AgentUpdateJob>(`/api/servers/agent-update-jobs/${id}/resume`, { method: "POST" }),
  createAgentUpdateJob: (payload: AgentUpdateJobPayload) =>
    request<AgentUpdateJob>("/api/servers/agent-update-jobs", {
      method: "POST",
      body: JSON.stringify(payload),
    }),

  terminalSessions: (id: string, limit = 50, cursor?: string) =>
    request<{ items: TerminalSession[]; nextCursor: string | null }>(
      serverPath(id, `/terminal-sessions${queryString({ limit, cursor })}`),
    ),
  createTerminalSession: (
    id: string,
    cols: number,
    rows: number,
    container?: { containerId: string; shell?: string; user?: string },
  ) =>
    request<TerminalTicket>(serverPath(id, "/terminal-sessions"), {
      method: "POST",
      body: JSON.stringify({
        shell: container?.shell ?? null,
        cols,
        rows,
        containerId: container?.containerId ?? null,
        user: container?.user ?? null,
      }),
    }),
  recordingText: (id: string, sessionId: string) =>
    requestText(serverPath(id, `/terminal-sessions/${sessionId}/recording`)),
  recordingUrl: (id: string, sessionId: string) =>
    serverPath(id, `/terminal-sessions/${sessionId}/recording`),
  deleteTerminalSession: (id: string, sessionId: string) =>
    request<void>(serverPath(id, `/terminal-sessions/${sessionId}`), { method: "DELETE" }),
};

function createIdempotencyKey(): string {
  if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
    return crypto.randomUUID();
  }

  return `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 12)}`;
}

/** 上传端点接原始文件流，需绕过 JSON 客户端以保留进度语义并避免 20s 超时。 */
async function uploadFile(url: string, file: File): Promise<ServerFileTransfer> {
  for (let attempt = 0; ; attempt += 1) {
    const response = await sendUpload(url, file);
    const text = await response.text();
    let body: Record<string, unknown> | null = null;
    if (text) {
      try {
        body = JSON.parse(text) as Record<string, unknown>;
      } catch {
        body = null;
      }
    }

    if (response.ok) {
      return body as unknown as ServerFileTransfer;
    }

    // 覆盖上传要求二次验证：完成 step-up 后重试一次原始请求。
    if (response.status === 403 && attempt === 0) {
      const parsed = parseErrorBody(body);
      const verified = await requestStepUp({
        error: parsed.code,
        required: parsed.required ?? undefined,
        windowSeconds: parsed.windowSeconds ?? undefined,
      });

      if (verified) {
        continue;
      }
    }

    const parsed = parseErrorBody(body);
    const message = parsed.message ?? `上传失败（${response.status}）。`;
    throw new ApiError(response.status, parsed.code, message, parsed.fields);
  }
}

/** 带进度的上传版本；XHR 是浏览器提供上传进度的唯一通道。 */
async function uploadFileWithProgress(
  url: string,
  file: File,
  onProgress: (ratio: number) => void,
): Promise<ServerFileTransfer> {
  for (let attempt = 0; ; attempt += 1) {
    const outcome = await sendUploadWithProgress(url, file, onProgress);

    if (outcome.status >= 200 && outcome.status < 300) {
      return outcome.body as unknown as ServerFileTransfer;
    }

    if (outcome.status === 403 && attempt === 0) {
      const parsed = parseErrorBody(outcome.body);
      const verified = await requestStepUp({
        error: parsed.code,
        required: parsed.required ?? undefined,
        windowSeconds: parsed.windowSeconds ?? undefined,
      });

      if (verified) {
        continue;
      }
    }

    const parsed = parseErrorBody(outcome.body);
    throw new ApiError(
      outcome.status,
      parsed.code,
      parsed.message ?? `上传失败（${outcome.status}）。`,
      parsed.fields,
    );
  }
}

function sendUploadWithProgress(
  url: string,
  file: File,
  onProgress: (ratio: number) => void,
): Promise<{ status: number; body: Record<string, unknown> | null }> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open("POST", url);
    xhr.withCredentials = true;
    xhr.setRequestHeader("X-Requested-With", REQUESTED_WITH);
    xhr.setRequestHeader("Content-Type", "application/octet-stream");

    xhr.upload.onprogress = (event) => {
      if (event.lengthComputable && event.total > 0) {
        onProgress(Math.min(1, event.loaded / event.total));
      }
    };

    xhr.onload = () => {
      let body: Record<string, unknown> | null = null;
      if (xhr.responseText) {
        try {
          body = JSON.parse(xhr.responseText) as Record<string, unknown>;
        } catch {
          body = null;
        }
      }

      resolve({ status: xhr.status, body });
    };

    xhr.onerror = () => reject(new ApiError(0, "network_error", "无法连接服务器，请检查网络。"));
    xhr.onabort = () => reject(new ApiError(0, "cancelled", "上传已取消。"));
    xhr.send(file);
  });
}

async function sendUpload(url: string, file: File): Promise<Response> {
  try {
    return await fetch(url, {
      method: "POST",
      credentials: "same-origin",
      headers: {
        "X-Requested-With": REQUESTED_WITH,
        "Content-Type": "application/octet-stream",
      },
      body: file,
    });
  } catch {
    throw new ApiError(0, "network_error", "无法连接服务器，请检查网络。");
  }
}

/** 相对 WS 路径按当前页面协议转成 ws/wss 绝对地址。 */
export function webSocketUrl(relative: string): string {
  const url = new URL(relative, window.location.origin);
  url.protocol = window.location.protocol === "https:" ? "wss:" : "ws:";
  return url.toString();
}
