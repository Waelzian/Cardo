import { useEffect, useRef, useState } from "react";
import { useReducedMotion } from "./useReducedMotion";

const revealed = new Set<string>();
const DURATION_MS = 480;

/**
 * 信号灯读数：同一个 key 在本次会话里首次出现时从 0 滚到目标值；
 * 之后直接显示新值，并通过 tick 回报一次变化（供颜色闪烁使用）。
 */
export function useCountUp(key: string, value: number) {
  const reduced = useReducedMotion();
  const first = !revealed.has(key);
  const [shown, setShown] = useState(first ? 0 : value);
  const previous = useRef<number | null>(null);
  const [tick, setTick] = useState(0);

  useEffect(() => {
    if (!Number.isFinite(value)) {
      return;
    }

    const animate = !revealed.has(key);
    revealed.add(key);

    if (animate && !reduced && value > 0) {
      const start = performance.now();
      let frame = 0;

      const step = (now: number) => {
        const progress = Math.min(1, (now - start) / DURATION_MS);
        setShown(Math.round(value * (1 - Math.pow(1 - progress, 4))));
        if (progress < 1) {
          frame = requestAnimationFrame(step);
        }
      };

      frame = requestAnimationFrame(step);
      previous.current = value;
      return () => cancelAnimationFrame(frame);
    }

    setShown(value);
    if (previous.current !== null && previous.current !== value) {
      setTick((count) => count + 1);
    }
    previous.current = value;
    return undefined;
  }, [key, reduced, value]);

  return { shown, tick };
}
