import { useCallback, useEffect, useRef, useState } from "react";
import { serversHostApi } from "@/panel/api";
import type { ServerLogSource } from "@/shared/api/types";

export type LogStreamStatus = "connecting" | "live" | "reconnecting" | "ended" | "failed";

const MAX_CHARS = 1_000_000;
const MAX_LINES = 5_000;

function trimBuffer(value: string): string {
  let text = value;

  if (text.length > MAX_CHARS) {
    text = text.slice(text.length - MAX_CHARS);
  }

  const lines = text.split("\n");
  if (lines.length > MAX_LINES) {
    text = lines.slice(-MAX_LINES).join("\n");
  }

  return text;
}

function decodeBase64(value: string): Uint8Array {
  const binary = atob(value);
  const bytes = new Uint8Array(binary.length);

  for (let index = 0; index < binary.length; index += 1) {
    bytes[index] = binary.charCodeAt(index);
  }

  return bytes;
}

type Options = {
  serverId: string;
  source: ServerLogSource;
  target: string;
  tail: number;
  paused: boolean;
};

/**
 * 服务器日志 SSE：base64 分块按 UTF-8 流式解码，缓冲区有上限；
 * 暂停只冻结视图，连接继续接收；服务端结束或出错后不再自动重连。
 */
export function useLogStream({ serverId, source, target, tail, paused }: Options) {
  const [text, setText] = useState("");
  const [status, setStatus] = useState<LogStreamStatus>("connecting");
  const [error, setError] = useState<string | null>(null);
  const [reloadToken, setReloadToken] = useState(0);
  const buffer = useRef("");
  const pausedRef = useRef(paused);
  const hiddenRef = useRef(false);
  const frame = useRef<number | null>(null);

  const flush = useCallback(() => {
    if (frame.current !== null) {
      return;
    }

    frame.current = window.requestAnimationFrame(() => {
      frame.current = null;
      if (!pausedRef.current && !hiddenRef.current) {
        setText(buffer.current);
      }
    });
  }, []);

  useEffect(() => {
    pausedRef.current = paused;
    if (!paused && !hiddenRef.current) {
      setText(buffer.current);
    }
  }, [paused]);

  useEffect(() => {
    const onVisibility = () => {
      hiddenRef.current = document.hidden;
      if (!document.hidden && !pausedRef.current) {
        setText(buffer.current);
      }
    };

    document.addEventListener("visibilitychange", onVisibility);
    return () => document.removeEventListener("visibilitychange", onVisibility);
  }, []);

  useEffect(() => {
    let disposed = false;
    let current: EventSource | null = null;
    let retryTimer: number | null = null;
    let attempt = 0;
    const decoder = new TextDecoder("utf-8");

    buffer.current = "";
    setText("");
    setError(null);
    setStatus("connecting");

    const append = (chunk: string) => {
      buffer.current = trimBuffer(buffer.current + chunk);
      flush();
    };

    const connect = () => {
      if (disposed) {
        return;
      }

      setStatus(attempt === 0 ? "connecting" : "reconnecting");
      const stream = new EventSource(serversHostApi.logStreamUrl(serverId, source, target, tail));
      current = stream;

      stream.addEventListener("open", () => {
        attempt = 0;
        setStatus("live");
      });

      stream.addEventListener("chunk", (event) => {
        try {
          const payload = JSON.parse((event as MessageEvent).data) as { chunk?: string };
          if (typeof payload.chunk === "string") {
            append(decoder.decode(decodeBase64(payload.chunk), { stream: true }));
          }
        } catch {
          // 单帧解析失败时丢弃该帧，后续数据继续。
        }
      });

      stream.addEventListener("end", () => {
        stream.close();
        if (current === stream) {
          current = null;
        }
        setStatus("ended");
      });

      stream.addEventListener("error", (event) => {
        const data = (event as MessageEvent).data;
        stream.close();
        if (current === stream) {
          current = null;
        }

        if (typeof data === "string") {
          try {
            const payload = JSON.parse(data) as { code?: string; message?: string };
            setError(payload.message ?? payload.code ?? null);
          } catch {
            setError(null);
          }
          setStatus("failed");
          return;
        }

        if (disposed) {
          return;
        }

        setStatus("reconnecting");
        const delay = Math.min(15_000, 1_000 * 2 ** Math.min(attempt, 4));
        attempt += 1;
        retryTimer = window.setTimeout(connect, delay);
      });
    };

    connect();

    return () => {
      disposed = true;
      if (retryTimer !== null) {
        window.clearTimeout(retryTimer);
      }
      current?.close();
      if (frame.current !== null) {
        window.cancelAnimationFrame(frame.current);
        frame.current = null;
      }
    };
  }, [serverId, source, target, tail, reloadToken, flush]);

  const reconnect = useCallback(() => setReloadToken((token) => token + 1), []);
  const clear = useCallback(() => {
    buffer.current = "";
    setText("");
  }, []);

  return { text, status, error, reconnect, clear };
}
