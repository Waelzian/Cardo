import { serversCoreApi } from "./servers/core";
import { serversOperationsApi } from "./servers/operations";
import { serversAgentTerminalApi } from "./servers/agents";

export type { ServerListParams } from "./servers/core";

export const serversApi = {
  ...serversCoreApi,
  ...serversOperationsApi,
  ...serversAgentTerminalApi,
};

/** 相对 WS 路径按当前页面协议转成 ws/wss 绝对地址。 */
export function webSocketUrl(relative: string): string {
  const url = new URL(relative, window.location.origin);
  url.protocol = window.location.protocol === "https:" ? "wss:" : "ws:";
  return url.toString();
}
