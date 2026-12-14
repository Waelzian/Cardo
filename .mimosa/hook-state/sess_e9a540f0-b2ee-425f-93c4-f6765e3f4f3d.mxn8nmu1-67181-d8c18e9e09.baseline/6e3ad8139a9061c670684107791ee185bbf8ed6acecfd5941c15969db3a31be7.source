import { queryString, request } from "@/shared/api/http";
import type {
  SaveServerCronPayload,
  ServerCronEntry,
  ServerCronList,
  ServerLogSource,
  ServerProcessList,
  ServerServiceDetail,
} from "@/shared/api/types";

const REQUESTED_WITH = "cardo-console";

function serverPath(id: string, suffix: string): string {
  return `/api/servers/${id}${suffix}`;
}

/** 主机实时观测：进程与端口、systemd 详情、SSE 日志流与托管 Cron。 */
export const serversHostApi = {
  processes: (id: string, limit = 500, sort: "cpu" | "memory" = "cpu") =>
    request<ServerProcessList>(
      serverPath(id, `/processes${queryString({ limit, sort })}`),
    ),

  serviceDetail: (id: string, unit: string) =>
    request<ServerServiceDetail>(
      serverPath(id, `/services/${encodeURIComponent(unit)}/detail`),
    ),

  /** EventSource 只能走 GET；同源 Cookie 认证，流内事件为 chunk/end/error。 */
  logStreamUrl: (id: string, source: ServerLogSource, target: string, tail = 200) =>
    serverPath(id, `/logs/stream${queryString({ source, target, tail })}`),

  cron: {
    list: (id: string) => request<ServerCronList>(serverPath(id, "/cron")),
    save: (id: string, payload: SaveServerCronPayload) =>
      request<ServerCronEntry>(serverPath(id, "/cron"), {
        method: "POST",
        headers: { "X-Requested-With": REQUESTED_WITH },
        body: JSON.stringify(payload),
      }),
    remove: (id: string, cronId: string) =>
      request<void>(serverPath(id, `/cron/${encodeURIComponent(cronId)}`), {
        method: "DELETE",
      }),
  },
};
