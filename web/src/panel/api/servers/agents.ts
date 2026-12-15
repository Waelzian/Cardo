import { queryString, request, requestText } from "@/shared/api/http";
import type {
  AgentRelease,
  AgentUpdateJob,
  AgentUpdateJobListResponse,
  AgentUpdateJobPayload,
  TerminalSession,
  TerminalTicket,
} from "@/shared/api/types";
import { serverPath } from "./shared";

export const serversAgentTerminalApi = {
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
