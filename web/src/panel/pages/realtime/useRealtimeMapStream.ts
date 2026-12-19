import { useEffect, useRef, useState } from "react";
import { realtimeMapStreamUrlFor } from "@/panel/api";
import type {
  RealtimeGatewayLoad,
  RealtimeTopIp,
  RealtimeTopRoute,
  RealtimeTrafficArc,
  RealtimeTrafficFrame,
  RealtimeTrafficSummary,
} from "@/shared/api/types";

export type RealtimeConnection =
  | "connecting"
  | "connected"
  | "reconnecting"
  | "disconnected";

export interface RealtimeAttackEntry extends RealtimeTrafficArc {
  firstSeen: number;
  lastSeen: number;
}

export interface RealtimeHistoryPoint {
  timestamp: number;
  totalQps: number;
  blockedQps: number;
  status2xx: number;
  status3xx: number;
  status4xx: number;
  status5xx: number;
}

export interface RealtimeMapState {
  summary: RealtimeTrafficSummary;
  arcs: RealtimeTrafficArc[];
  attacks: RealtimeAttackEntry[];
  topRoutes: RealtimeTopRoute[];
  topIps: RealtimeTopIp[];
  gateways: RealtimeGatewayLoad[];
  history: RealtimeHistoryPoint[];
  sampled: boolean;
  degraded: boolean;
  connection: RealtimeConnection;
  lastFrameAt: number | null;
}

const EMPTY_SUMMARY: RealtimeTrafficSummary = {
  totalQps: 0,
  blockedQps: 0,
  arcs: 0,
  unresolved: 0,
  status2xx: 0,
  status3xx: 0,
  status4xx: 0,
  status5xx: 0,
};

const ARC_WINDOW_SECONDS = 5;
const ATTACK_WINDOW_SECONDS = 10 * 60;
/** 60 秒趋势窗口：SSE 每帧一个点，约 1Hz。 */
export const HISTORY_WINDOW_POINTS = 60;

export function useRealtimeMapStream(enabled: boolean, gatewayId?: string): RealtimeMapState {
  const [state, setState] = useState<RealtimeMapState>({
    summary: EMPTY_SUMMARY,
    arcs: [],
    attacks: [],
    topRoutes: [],
    topIps: [],
    gateways: [],
    history: [],
    sampled: false,
    degraded: false,
    connection: "connecting",
    lastFrameAt: null,
  });

  const arcsRef = useRef(new Map<string, { arc: RealtimeTrafficArc; lastSeen: number }>());
  const attacksRef = useRef(new Map<string, RealtimeAttackEntry>());
  const historyRef = useRef<RealtimeHistoryPoint[]>([]);

  useEffect(() => {
    if (!enabled) {
      setState((previous) => ({ ...previous, connection: "disconnected" }));
      return;
    }

    let disposed = false;
    let source: EventSource | null = null;
    let retryTimer: number | null = null;
    let attempt = 0;

    const clearRetry = () => {
      if (retryTimer !== null) {
        window.clearTimeout(retryTimer);
        retryTimer = null;
      }
    };

    const applyFrame = (frame: RealtimeTrafficFrame) => {
      const now = frame.timestamp || Math.floor(Date.now() / 1000);

      for (const arc of frame.arcs) {
        const key = `${arc.srcIp}|${arc.dstGatewayId ?? arc.dstLabel}|${arc.isAttack}`;
        arcsRef.current.set(key, { arc, lastSeen: now });

        if (arc.isAttack) {
          const alertKey = `${arc.srcIp}|${arc.rejectReason ?? ""}|${arc.samplePath ?? ""}`;
          const existing = attacksRef.current.get(alertKey);
          attacksRef.current.set(alertKey, {
            ...arc,
            firstSeen: existing?.firstSeen ?? now,
            lastSeen: now,
          });
        }
      }

      const arcCutoff = now - ARC_WINDOW_SECONDS;
      for (const [key, item] of arcsRef.current) {
        if (item.lastSeen < arcCutoff) {
          arcsRef.current.delete(key);
        }
      }

      const attackCutoff = now - ATTACK_WINDOW_SECONDS;
      for (const [key, item] of attacksRef.current) {
        if (item.lastSeen < attackCutoff) {
          attacksRef.current.delete(key);
        }
      }

      const attacks = [...attacksRef.current.values()]
        .sort((left, right) => right.lastSeen - left.lastSeen)
        .slice(0, 60);

      const summary = frame.summary;
      const point: RealtimeHistoryPoint = {
        timestamp: now,
        totalQps: summary.totalQps,
        blockedQps: summary.blockedQps,
        status2xx: summary.status2xx ?? 0,
        status3xx: summary.status3xx ?? 0,
        status4xx: summary.status4xx ?? 0,
        status5xx: summary.status5xx ?? 0,
      };
      historyRef.current = [...historyRef.current, point].slice(-HISTORY_WINDOW_POINTS);

      setState({
        summary,
        arcs: [...arcsRef.current.values()].map((item) => item.arc),
        attacks,
        topRoutes: frame.topRoutes ?? [],
        topIps: frame.topIps ?? [],
        gateways: frame.gateways ?? [],
        history: historyRef.current,
        sampled: frame.sampled,
        degraded: frame.degraded,
        connection: "connected",
        lastFrameAt: Date.now(),
      });
    };

    const connect = () => {
      if (disposed || document.hidden) {
        return;
      }

      clearRetry();
      setState((previous) => ({
        ...previous,
        connection: attempt === 0 ? "connecting" : "reconnecting",
      }));

      const next = new EventSource(realtimeMapStreamUrlFor(gatewayId));
      source = next;

      next.addEventListener("open", () => {
        attempt = 0;
        setState((previous) => ({ ...previous, connection: "connected" }));
      });

      next.addEventListener("traffic_frame", (event) => {
        try {
          applyFrame(JSON.parse(event.data) as RealtimeTrafficFrame);
        } catch {
          // 忽略单帧解析失败，下一帧继续。
        }
      });

      next.addEventListener("error", () => {
        next.close();
        if (source === next) {
          source = null;
        }

        if (disposed) {
          return;
        }

        setState((previous) => ({ ...previous, connection: "reconnecting" }));
        const delay = Math.min(15_000, 1_000 * 2 ** Math.min(attempt, 4));
        attempt += 1;
        retryTimer = window.setTimeout(connect, delay);
      });
    };

    const onVisibilityChange = () => {
      if (document.hidden) {
        clearRetry();
        source?.close();
        source = null;
        setState((previous) => ({ ...previous, connection: "disconnected" }));
        return;
      }

      attempt = 0;
      connect();
    };

    document.addEventListener("visibilitychange", onVisibilityChange);
    connect();

    return () => {
      disposed = true;
      clearRetry();
      source?.close();
      document.removeEventListener("visibilitychange", onVisibilityChange);
    };
  }, [enabled, gatewayId]);

  return state;
}
