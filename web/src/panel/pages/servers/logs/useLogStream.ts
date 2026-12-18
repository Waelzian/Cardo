import { useCallback, useEffect, useRef, useState } from "react";
import { serversHostApi } from "@/panel/api";
import { REQUESTED_WITH } from "@/panel/api/servers/shared";
import type { ServerLogSource } from "@/shared/api/types";
import { SSE_BLOCK_SEPARATOR, decodeBase64, parseSseBlock, trimBuffer } from "./logStreamProtocol";

export type LogStreamStatus = "connecting" | "live" | "reconnecting" | "ended" | "failed";

type Options = {
  serverId: string;
  source: ServerLogSource;
  target: string;
  tail: number;
  paused: boolean;
};

/**
 * 服务器日志 SSE：fetch 流式读取以区分 HTTP 错误与网络断连；
 * base64 分块按 UTF-8 解码，缓冲区有上限；暂停只冻结视图，连接继续接收。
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
    let controller: AbortController | null = null;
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

    const handleBlock = (block: string, state: { finished: boolean }) => {
      const parsed = parseSseBlock(block);
      if (!parsed) {
        return;
      }

      if (parsed.event === "chunk") {
        try {
          const payload = JSON.parse(parsed.data) as { chunk?: string };
          if (typeof payload.chunk === "string") {
            append(decoder.decode(decodeBase64(payload.chunk), { stream: true }));
          }
        } catch {
          // 单帧解析失败时丢弃该帧，后续数据继续。
        }
        return;
      }

      if (parsed.event === "end") {
        state.finished = true;
        setStatus("ended");
        return;
      }

      if (parsed.event === "error") {
        state.finished = true;
        let message: string | null = null;
        try {
          const payload = JSON.parse(parsed.data) as { code?: string; message?: string };
          message = payload.message ?? payload.code ?? null;
        } catch {
          message = parsed.data || null;
        }
        setError(message);
        setStatus("failed");
      }
    };

    function scheduleRetry() {
      if (disposed) {
        return;
      }
      setStatus("reconnecting");
      const delay = Math.min(15_000, 1_000 * 2 ** Math.min(attempt, 4));
      attempt += 1;
      retryTimer = window.setTimeout(() => {
        retryTimer = null;
        connect();
      }, delay);
    }

    function connect() {
      if (disposed) {
        return;
      }

      setStatus(attempt === 0 ? "connecting" : "reconnecting");
      const abort = new AbortController();
      controller = abort;

      void (async () => {
        let finished = false;
        try {
          const response = await fetch(serversHostApi.logStreamUrl(serverId, source, target, tail), {
            credentials: "same-origin",
            headers: {
              "X-Requested-With": REQUESTED_WITH,
              Accept: "text/event-stream",
            },
            signal: abort.signal,
          });

          if (disposed || abort.signal.aborted) {
            return;
          }

          if (!response.ok) {
            let message = `HTTP ${response.status}`;
            try {
              const body = await response.json() as { code?: string; message?: string };
              message = body.message ?? body.code ?? message;
            } catch {
              // 保留 HTTP 状态文本。
            }
            setError(message);
            setStatus("failed");
            return;
          }

          if (!response.body) {
            setError("empty_stream");
            setStatus("failed");
            return;
          }

          attempt = 0;
          setStatus("live");
          const reader = response.body
            .pipeThrough(new TextDecoderStream())
            .getReader();
          let pending = "";

          for (;;) {
            const { value, done } = await reader.read();
            if (disposed) {
              await reader.cancel().catch(() => undefined);
              return;
            }
            if (done) { break; }

            pending += value;
            let match = SSE_BLOCK_SEPARATOR.exec(pending);
            while (match) {
              const block = pending.slice(0, match.index);
              pending = pending.slice(match.index + match[0].length);
              const state = { finished: false };
              handleBlock(block, state);
              if (state.finished) {
                finished = true;
                await reader.cancel().catch(() => undefined);
                break;
              }
              match = SSE_BLOCK_SEPARATOR.exec(pending);
            }
            if (finished) { break; }
          }

          if (disposed) { return; }
          if (!finished && pending.trim()) {
            const state = { finished: false };
            handleBlock(pending, state);
            finished = state.finished;
          }
          if (!finished) {
            scheduleRetry();
          }
        } catch {
          if (disposed || abort.signal.aborted) { return; }
          scheduleRetry();
        } finally {
          if (controller === abort) { controller = null; }
        }
      })();
    }

    connect();

    return () => {
      disposed = true;
      if (retryTimer !== null) {
        window.clearTimeout(retryTimer);
      }
      controller?.abort();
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
