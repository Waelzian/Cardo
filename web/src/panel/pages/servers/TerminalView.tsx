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

/**
 * 只负责挂载 xterm 与 WebSocket 桥接；会话录制由服务端完成。
 * 二进制帧首字节区分控制（0x01）与输入（0x00），文本帧仅承载服务端控制消息。
 */
export function TerminalView({ url, ticket, onClose }: {
  url: string;
  ticket: string;
  onClose: () => void;
}) {
  const hostRef = useRef<HTMLDivElement>(null);
  const onCloseRef = useRef(onClose);

  useEffect(() => {
    onCloseRef.current = onClose;
  }, [onClose]);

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

    const sendSize = () => {
      sendFrame(1, encoder.encode(JSON.stringify({
        type: "resize",
        cols: term.cols,
        rows: term.rows,
      })));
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

    socket.addEventListener("open", () => {
      refit();
      term.focus();
    });

    socket.addEventListener("message", (event) => {
      if (typeof event.data === "string") {
        if (event.data.startsWith("{")) {
          try {
            const control = JSON.parse(event.data) as { type?: unknown };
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
        onCloseRef.current();
      }
    };
    socket.addEventListener("close", ended);
    socket.addEventListener("error", ended);

    const input = term.onData((data) => {
      sendFrame(0, encoder.encode(data));
    });

    const observer = new ResizeObserver(() => {
      window.requestAnimationFrame(refit);
    });
    observer.observe(host);
    refit();

    return () => {
      disposed = true;
      observer.disconnect();
      input.dispose();
      socket.close();
      term.dispose();
    };
  }, [url]);

  return <div className="servers-terminal-host" ref={hostRef} />;
}
