import type {
  KeyboardEvent as ReactKeyboardEvent,
  PointerEvent as ReactPointerEvent,
} from "react";
import { useState } from "react";
import { pickChartIndex } from "./timeSeriesChartModel";

export function useTimeSeriesCursor({
  times,
  plotWidth,
  domainStart,
  span,
}: {
  times: readonly number[];
  plotWidth: number;
  domainStart: number;
  span: number;
}) {
  const [cursor, setCursor] = useState<number | null>(null);

  const handlePointer = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (plotWidth <= 0 || times.length === 0) {
      return;
    }

    setCursor(pickChartIndex(
      event.clientX,
      event.currentTarget.getBoundingClientRect(),
      times,
      plotWidth,
      domainStart,
      span,
    ));
  };

  const handleKey = (event: ReactKeyboardEvent<HTMLDivElement>) => {
    if (times.length === 0) {
      return;
    }

    const last = times.length - 1;

    if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
      event.preventDefault();
      setCursor((current) => {
        const base = current ?? last;
        return Math.max(0, Math.min(last, base + (event.key === "ArrowLeft" ? -1 : 1)));
      });
      return;
    }

    if (event.key === "Home") {
      event.preventDefault();
      setCursor(0);
      return;
    }

    if (event.key === "End") {
      event.preventDefault();
      setCursor(last);
      return;
    }

    if (event.key === "Escape") {
      setCursor(null);
    }
  };

  return { cursor, setCursor, handlePointer, handleKey };
}
