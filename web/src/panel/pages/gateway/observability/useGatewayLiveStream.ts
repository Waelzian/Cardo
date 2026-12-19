import { useEffect, useRef, useState } from "react";
import { observabilityApi } from "@/panel/api";
import type { GatewayLiveFrame } from "@/shared/api/types";

export type GatewayLiveStatus = "idle" | "connecting" | "connected" | "paused" | "error";

const MAX_FRAMES = 120;

export function useGatewayLiveStream(deploymentId: string | null, active: boolean) {
  const [frames, setFrames] = useState<GatewayLiveFrame[]>([]);
  const [status, setStatus] = useState<GatewayLiveStatus>("idle");
  const bufferRef = useRef<GatewayLiveFrame[]>([]);

  useEffect(() => {
    bufferRef.current = [];
    setFrames([]);
  }, [deploymentId]);

  useEffect(() => {
    if (!active || !deploymentId) {
      setStatus("idle");
      return;
    }

    let disposed = false;
    let source: EventSource | null = null;

    const close = () => {
      source?.close();
      source = null;
    };

    const connect = () => {
      if (disposed) return;
      if (document.hidden) {
        close();
        setStatus("paused");
        return;
      }

      close();
      setStatus("connecting");
      const es = new EventSource(observabilityApi.gatewayLiveUrl(deploymentId), {
        withCredentials: true,
      });
      source = es;

      es.addEventListener("open", () => {
        if (!disposed) setStatus("connected");
      });

      es.addEventListener("frame", (event) => {
        if (disposed) return;
        try {
          const parsed = JSON.parse((event as MessageEvent<string>).data) as GatewayLiveFrame;
          bufferRef.current = [...bufferRef.current, parsed].slice(-MAX_FRAMES);
          setFrames(bufferRef.current);
          setStatus(parsed.degraded ? "error" : "connected");
        } catch {
          // 忽略非法帧。
        }
      });

      es.addEventListener("error", () => {
        if (!disposed) setStatus("error");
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
  }, [deploymentId, active]);

  const latest = frames.length > 0 ? frames[frames.length - 1] : null;
  return { frames, latest, status };
}
