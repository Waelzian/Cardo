import { request } from "@/shared/api/http";
import type {
  SaveServerCommandTemplatePayload,
  ServerCommandTemplate,
} from "@/shared/api/types";

/** 命令模板库：跨服务器共享，只保存白名单动作与默认目标。 */
export const commandTemplatesApi = {
  list: () => request<ServerCommandTemplate[]>("/api/servers/command-templates"),
  create: (payload: SaveServerCommandTemplatePayload) =>
    request<ServerCommandTemplate>("/api/servers/command-templates", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  update: (id: string, payload: SaveServerCommandTemplatePayload) =>
    request<ServerCommandTemplate>(`/api/servers/command-templates/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  remove: (id: string) =>
    request<void>(`/api/servers/command-templates/${id}`, { method: "DELETE" }),
};
