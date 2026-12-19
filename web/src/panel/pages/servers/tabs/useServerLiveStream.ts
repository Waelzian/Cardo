import { useEffect, useRef, useState } from "react";
import { serversApi } from "@/panel/api";
import type { ServerMetricSample } from "@/shared/api/types";

const MAX_POINTS = 300;

export function useServerLiveStream(serverId: string, active: boolean) {
  const [samples, setSamples] = useState<ServerMetricSample[]>([]);
  const [fallback, setFallback] = useState(false);
  const bufferRef = useRef<ServerMetricSample[]>([]);

  useEffect(() => {
    bufferRef.current = [];
    setSamples([]);
    setFallback(false);
  }, [serverId]);

  useEffect(() => {
    if (!active) {
      setFallback(false);
      return;
    }

    let disposed = false;
    let source: EventSource | null = null;

    const close = () => {
      source?.close();
      source = null;
    };

    const connect = () => {
      if (disposed || document.hidden) {
        close();
        return;
      }

      close();
      setFallback(false);
      const es = new EventSource(serversApi.telemetryLiveStreamUrl(serverId), {
        withCredentials: true,
      });
      source = es;

      es.addEventListener("snapshot", (event) => {
        if (disposed) return;
        try {
          const initial = JSON.parse((event as MessageEvent<string>).data) as ServerMetricSample[];
          bufferRef.current = initial.slice(-MAX_POINTS);
          setSamples(bufferRef.current);
          setFallback(false);
        } catch {
          // 忽略异常快照帧。
        }
      });

      es.addEventListener("sample", (event) => {
        if (disposed) return;
        try {
          const sample = JSON.parse((event as MessageEvent<string>).data) as ServerMetricSample;
          bufferRef.current = [...bufferRef.current, sample].slice(-MAX_POINTS);
          setSamples(bufferRef.current);
          setFallback(false);
        } catch {
          // 忽略异常增量帧。
        }
      });

      es.addEventListener("error", () => {
        if (!disposed) setFallback(true);
      });
    };

    const onVisibility = () => connect();
    document.addEventListener("visibilitychange", onVisibility);
    connect();

    return () => {
      disposed = true;
      close();
      document.removeEventListener("visibilitychange", onVisibility);
    };
  }, [serverId, active]);

  return { samples, fallback };
}
