import { useMemo } from "react";
import type { NetworkTrafficSeriesPoint } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatBps, formatTimeTick } from "./trafficFormat";

type Props = {
  points: NetworkTrafficSeriesPoint[];
  stepSeconds: number;
};

const W = 720;
const H = 180;
const PAD_X = 8;
const PAD_Y = 14;

export function NetworkTrafficChart({ points, stepSeconds }: Props) {
  const { t } = useI18n();

  const chart = useMemo(() => {
    if (points.length < 2) {
      return null;
    }

    const maxVal = Math.max(
      1024,
      ...points.map((p) => Math.max(p.bytesInPerSec, p.bytesOutPerSec)),
    );
    const innerW = W - PAD_X * 2;
    const innerH = H - PAD_Y * 2;

    const toXY = (idx: number, val: number) => {
      const x = PAD_X + (idx / (points.length - 1)) * innerW;
      const y = PAD_Y + innerH - (Math.max(0, val) / maxVal) * innerH;
      return `${x.toFixed(1)},${y.toFixed(1)}`;
    };

    const inLine = points.map((p, i) => toXY(i, p.bytesInPerSec)).join(" ");
    const outLine = points.map((p, i) => toXY(i, p.bytesOutPerSec)).join(" ");
    const baselineY = (PAD_Y + innerH).toFixed(1);
    const inArea = `${PAD_X},${baselineY} ${inLine} ${(PAD_X + innerW).toFixed(1)},${baselineY}`;

    return {
      maxVal,
      inLine,
      outLine,
      inArea,
      startLabel: formatTimeTick(points[0].timestamp),
      midLabel: formatTimeTick(points[Math.floor(points.length / 2)].timestamp),
      endLabel: formatTimeTick(points[points.length - 1].timestamp),
    };
  }, [points]);

  return (
    <section className="nt-card">
      <div className="nt-card__head">
        <h3 className="nt-card__title">{t("networkTraffic.chart.title")}</h3>
        <div className="nt-chart__legend">
          <span className="nt-legend-item">
            <i className="nt-swatch nt-swatch--in" aria-hidden="true" />
            {t("networkTraffic.chart.inbound")}
          </span>
          <span className="nt-legend-item">
            <i className="nt-swatch nt-swatch--out" aria-hidden="true" />
            {t("networkTraffic.chart.outbound")}
          </span>
          <span className="nt-meta">{t("networkTraffic.chart.step", { seconds: stepSeconds })}</span>
        </div>
      </div>

      {!chart ? (
        <p className="nt-empty">{t("networkTraffic.chart.empty")}</p>
      ) : (
        <div className="nt-chart-wrap">
          <svg
            viewBox={`0 0 ${W} ${H}`}
            className="nt-chart-svg"
            role="img"
            aria-label={t("networkTraffic.chart.title")}
          >
            <line x1={PAD_X} y1={PAD_Y} x2={W - PAD_X} y2={PAD_Y} className="nt-grid-line" />
            <line x1={PAD_X} y1={H / 2} x2={W - PAD_X} y2={H / 2} className="nt-grid-line" />
            <line x1={PAD_X} y1={H - PAD_Y} x2={W - PAD_X} y2={H - PAD_Y} className="nt-grid-line" />
            <polygon points={chart.inArea} className="nt-area--in" />
            <polyline points={chart.inLine} className="nt-line nt-line--in" fill="none" />
            <polyline points={chart.outLine} className="nt-line nt-line--out" fill="none" />
          </svg>
          <div className="nt-chart-axis">
            <span>{chart.startLabel}</span>
            <span>{chart.midLabel}</span>
            <span>{chart.endLabel} · max {formatBps(chart.maxVal)}</span>
          </div>
        </div>
      )}
    </section>
  );
}
