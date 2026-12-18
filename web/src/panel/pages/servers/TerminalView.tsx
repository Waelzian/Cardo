import "@xterm/xterm/css/xterm.css";
import { FitAddon } from "@xterm/addon-fit";
import { Terminal } from "@xterm/xterm";
import { useEffect, useRef } from "react";

const THEME = {
  background: "#131923",
  foreground: "#e8f2fa",
  cursor: "#70e0cd",
  cursorAccent: "#131923",
  selectionBackground: "#3d4b5c",
};

export type TerminalStatus = {
  connected: boolean;
  rttMs: number | null;
  cols: number;
  rows: number;
};

/**
 * xterm 与 WebSocket 桥接；服务端按二进制首字节区分控制（0x01）与输入（0x00）。
 * 控制帧 ping 由面板直接回 pong，用于 RTT 徽章，不进入终端录制。
 */
export function TerminalView({ url, ticket, clearToken = 0, onClose, onStatus }: {
  url: string;
  ticket: string;
  clearToken?: number;
  onClose: () => void;
  onStatus?: (status: TerminalStatus) => void;
}) {
  const hostRef = useRef<HTMLDivElement>(null);
  const onCloseRef = useRef(onClose);
  const onStatusRef = useRef(onStatus);
  const termRef = useRef<Terminal | null>(null);

  useEffect(() => {
    onCloseRef.current = onClose;
    onStatusRef.current = onStatus;
  }, [onClose, onStatus]);

  useEffect(() => {
    termRef.current?.clear();
  }, [clearToken]);

  useEffect(() => {
    const host = hostRef.current;
    if (!host) {
      return;
    }

    const term = new Terminal({
      cursorBlink: true,
      fontSize: 13,
      fontFamily: '"Geist Mono", ui-monospace, "SFMono-Regular", Consolas, monospace',
      scrollback: 5000,
      theme: THEME,
    });
    const fit = new FitAddon();
    term.loadAddon(fit);
    term.open(host);
    termRef.current = term;

    const socket = new WebSocket(url, [`cardo-ticket.${ticket}`]);
    socket.binaryType = "arraybuffer";
    const decoder = new TextDecoder("utf-8");
    const encoder = new TextEncoder();
    let disposed = false;

    const sendFrame = (kind: number, payload: Uint8Array): void => {
      if (socket.readyState !== WebSocket.OPEN) {
        return;
      }

      const frame = new Uint8Array(payload.length + 1);
      frame[0] = kind;
      frame.set(payload, 1);
      socket.send(frame);
    };

    const publish = (rttMs: number | null, connected: boolean) => {
      if (disposed) {
        return;
      }
      onStatusRef.current?.({ connected, rttMs, cols: term.cols, rows: term.rows });
    };

    const sendSize = () => {
      sendFrame(1, encoder.encode(JSON.stringify({
        type: "resize",
        cols: term.cols,
        rows: term.rows,
      })));
      publish(null, socket.readyState === WebSocket.OPEN);
    };

    const refit = () => {
      if (disposed) {
        return;
      }

      try {
        fit.fit();
        sendSize();
      } catch {
        // 容器尚未布局完成时忽略。
      }
    };

    const ping = window.setInterval(() => {
      sendFrame(1, encoder.encode(JSON.stringify({ type: "ping", at: Date.now() })));
    }, 5000);

    socket.addEventListener("open", () => {
      if (disposed) {
        return;
      }
      refit();
      term.focus();
      publish(null, true);
      sendFrame(1, encoder.encode(JSON.stringify({ type: "ping", at: Date.now() })));
    });

    socket.addEventListener("message", (event) => {
      if (disposed) {
        return;
      }
      if (typeof event.data === "string") {
        if (event.data.startsWith("{")) {
          try {
            const control = JSON.parse(event.data) as { type?: unknown; at?: unknown };
            if (control.type === "pong" && typeof control.at === "number") {
              publish(Math.max(0, Date.now() - control.at), true);
              return;
            }
            if (control.type === "exit") {
              ended();
              return;
            }
          } catch {
            // 非控制 JSON，按普通终端输出处理。
          }
        }
        term.write(event.data);
        return;
      }

      if (event.data instanceof ArrayBuffer) {
        term.write(decoder.decode(new Uint8Array(event.data), { stream: true }));
      }
    });

    let notified = false;
    const ended = () => {
      if (!disposed && !notified) {
        notified = true;
        onStatusRef.current?.({ connected: false, rttMs: null, cols: term.cols, rows: term.rows });
        onCloseRef.current();
      }
    };
    socket.addEventListener("close", ended);
    socket.addEventListener("error", ended);

    const input = term.onData((data) => {
      if (disposed) {
        return;
      }
      sendFrame(0, encoder.encode(data));
    });

    const observer = new ResizeObserver(() => {
      window.requestAnimationFrame(refit);
    });
    observer.observe(host);
    refit();

    return () => {
      disposed = true;
      window.clearInterval(ping);
      observer.disconnect();
      input.dispose();
      socket.close();
      term.dispose();
      termRef.current = null;
    };
  }, [url, ticket]);

  return <div className="servers-terminal-host" ref={hostRef} />;
}
