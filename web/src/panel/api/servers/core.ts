import { queryString, request } from "@/shared/api/http";
import type {
  Server,
  ServerAgentCertificate,
  ServerDefaults,
  ServerEnrollmentToken,
  ServerFileContent,
  ServerFileList,
  ServerFileOpResult,
  SaveServerFileResponse,
  ServerFileTransfer,
  ServerInterfacesResponse,
  ServerListResponse,
  ServerMetricSample,
  ServerPayload,
  ServerSummary,
  ServerTelemetry,
  UpdateServerPayload,
} from "@/shared/api/types";
import { serverPath } from "./shared";
import { uploadFile, uploadFileWithProgress } from "./upload";

export interface ServerListParams extends Record<string, string | number | boolean | null | undefined> {
  limit?: number;
  cursor?: string;
  status?: string;
  tag?: string;
  q?: string;
}

export const serversCoreApi = {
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
  interfaces: (id: string, window = "1h") =>
    request<ServerInterfacesResponse>(serverPath(id, `/telemetry/interfaces${queryString({ window })}`)),
  telemetryLive: (id: string) =>
    request<ServerMetricSample[]>(serverPath(id, "/telemetry/live")),
  telemetryLiveStreamUrl: (id: string) =>
    serverPath(id, "/telemetry/live/stream"),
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
    upload: (id: string, path: string, file: File, overwrite = false, signal?: AbortSignal) =>
      uploadFile(
        serverPath(id, `${overwrite ? "/files/overwrite" : "/files/upload"}${queryString({ path })}`),
        file,
        signal,
      ),
    uploadWithProgress: (
      id: string,
      path: string,
      file: File,
      overwrite: boolean,
      onProgress: (ratio: number) => void,
      signal?: AbortSignal,
    ) =>
      uploadFileWithProgress(
        serverPath(id, `${overwrite ? "/files/overwrite" : "/files/upload"}${queryString({ path })}`),
        file,
        onProgress,
        signal,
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
};
