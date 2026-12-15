export type ChartPoint = { x: number; y: number };

export type ChartScale = { lo: number; hi: number; ticks: number[] };

export function niceScale(low: number, high: number): ChartScale {
  const lo = Math.max(0, Number.isFinite(low) ? low : 0);
  const hi = Number.isFinite(high) && high > lo ? high : lo + 1;
  const rawStep = (hi - lo) / 2;
  const power = 10 ** Math.floor(Math.log10(rawStep));
  const norm = rawStep / power;
  const step = (norm <= 1 ? 1 : norm <= 2 ? 2 : norm <= 5 ? 5 : 10) * power;
  const base = Math.floor(lo / step) * step;
  const top = Math.max(base + step, Math.ceil(hi / step) * step);
  const ticks: number[] = [];

  for (let value = base; value <= top + step / 2; value += step) {
    ticks.push(Number(value.toFixed(6)));
  }

  return { lo: base, hi: top, ticks };
}

/** 数据缺口会断开折线，而不是跨缺口连线。 */
export function linePath(points: ReadonlyArray<ChartPoint | null>): string {
  let path = "";
  let drawing = false;

  for (const point of points) {
    if (!point) {
      drawing = false;
      continue;
    }

    path += `${drawing ? "L" : "M"}${point.x.toFixed(2)},${point.y.toFixed(2)}`;
    drawing = true;
  }

  return path;
}
