import { webSocketUrl } from "@/panel/api";
import type { TerminalTicket } from "@/shared/api/types";

/**
 * 会话已创建但页面已离开/用户已取消时，建立并立即关闭 WebSocket，
 * 让桥接层关闭会话并持久化录制，避免遗留悬挂的终端会话。
 */
export function closeOrphanTicket(ticket: Pick<TerminalTicket, "ticket" | "webSocketUrl">): void {
  if (typeof WebSocket === "undefined") {
    return;
  }

  let socket: WebSocket | null = null;
  let timer: number | null = null;

  const finish = () => {
    const current = socket;
    socket = null;
    if (current) {
      current.onopen = null;
      current.onerror = null;
      current.onclose = null;
      try {
        current.close();
      } catch {
        // 连接已关闭。
      }
    }
    if (timer !== null) {
      window.clearTimeout(timer);
      timer = null;
    }
  };

  try {
    socket = new WebSocket(webSocketUrl(ticket.webSocketUrl), [`cardo-ticket.${ticket.ticket}`]);
  } catch {
    return;
  }

  socket.onopen = finish;
  socket.onerror = finish;
  socket.onclose = finish;
  timer = window.setTimeout(finish, 5000);
}
