import { ApiError, queryString, request, requestText } from "./http";
import type {
  Server,
  ServerAgentCertificate,
  ServerCommand,
  ServerContainerLogs,
  ServerEnrollmentToken,
  ServerFileList,
  ServerFileOpResult,
  ServerFileTransfer,
  ServerInventory,
  ServerListResponse,
  ServerPayload,
  ServerTelemetry,
  TerminalSession,
  TerminalTicket,
  UpdateServerPayload,
} from "./types";

const REQUESTED_WITH = "cardo-console";

function serverPath(id: string, suffix = ""): string {
  return `/api/servers/${id}${suffix}`;
}

export const serversApi = {
  list: () => request<ServerListResponse>("/api/servers"),
  get: (id: string) => request<Server>(serverPath(id)),
  create: (payload: ServerPayload) =>
    request<Server>("/api/servers", { method: "POST", body: JSON.stringify(payload) }),
  update: (id: string, payload: UpdateServerPayload) =>
    request<Server>(serverPath(id), { method: "PUT", body: JSON.stringify(payload) }),
  remove: (id: string) => request<void>(serverPath(id), { method: "DELETE" }),
  telemetry: (id: string, limit = 120) =>
    request<ServerTelemetry>(serverPath(id, `/telemetry${queryString({ limit })}`)),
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
    upload: (id: string, path: string, file: File) =>
      uploadFile(serverPath(id, `/files/upload${queryString({ path })}`), file),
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
  },

  inventory: (id: string) => request<ServerInventory>(serverPath(id, "/inventory")),
  refreshInventory: (id: string) =>
    request<ServerInventory>(serverPath(id, "/inventory/refresh"), { method: "POST" }),
  containerLogs: (id: string, containerId: string, tail = 200) =>
    request<ServerContainerLogs>(
      serverPath(id, `/containers/${encodeURIComponent(containerId)}/logs${queryString({ tail })}`),
    ),

  commands: (id: string) =>
    request<{ items: ServerCommand[] }>(serverPath(id, "/commands")),
  createCommand: (id: string, action: string, target: string, reason: string | null) =>
    request<ServerCommand>(serverPath(id, "/commands"), {
      method: "POST",
      body: JSON.stringify({ action, target, reason }),
    }),
  approveCommand: (id: string, commandId: string) =>
    request<ServerCommand>(serverPath(id, `/commands/${commandId}/approve`), { method: "POST" }),
  rejectCommand: (id: string, commandId: string, reason: string | null) =>
    request<ServerCommand>(serverPath(id, `/commands/${commandId}/reject`), {
      method: "POST",
      body: JSON.stringify({ reason }),
    }),

  terminalSessions: (id: string) =>
    request<{ items: TerminalSession[] }>(serverPath(id, "/terminal-sessions")),
  createTerminalSession: (id: string, cols: number, rows: number) =>
    request<TerminalTicket>(serverPath(id, "/terminal-sessions"), {
      method: "POST",
      body: JSON.stringify({ shell: null, cols, rows }),
    }),
  recordingText: (id: string, sessionId: string) =>
    requestText(serverPath(id, `/terminal-sessions/${sessionId}/recording`)),
};

/** 上传端点接原始文件流，需绕过 JSON 客户端以保留进度语义并避免 20s 超时。 */
async function uploadFile(url: string, file: File): Promise<ServerFileTransfer> {
  let response: Response;
  try {
    response = await fetch(url, {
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

  const code = String(body?.code ?? body?.error ?? "request_failed");
  const message = String(body?.message ?? body?.title ?? `上传失败（${response.status}）。`);
  throw new ApiError(response.status, code, message);
}

/** 相对 WS 路径按当前页面协议转成 ws/wss 绝对地址。 */
export function webSocketUrl(relative: string): string {
  const url = new URL(relative, window.location.origin);
  url.protocol = window.location.protocol === "https:" ? "wss:" : "ws:";
  return url.toString();
}
