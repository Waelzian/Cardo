import type { ReactNode } from "react";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import type { Tone } from "./telemetryChartFormat";

export type LegendEntry = {
  label: string;
  tone: "accent" | "ink" | "muted";
  dashed?: boolean;
};

export function TelemetryMetricPanel({ title, value, detail, tone = "normal", badge, legend, children }: {
  title: string;
  value: string;
  detail?: string;
  tone?: Tone;
  badge?: string;
  legend?: LegendEntry[];
  children: ReactNode;
}) {
  return (
    <section className="telemetry-panel">
      <header className="telemetry-panel__head">
        <h3>{title}</h3>
        {badge ? <StatusBadge tone="danger">{badge}</StatusBadge> : null}
        {legend ? (
          <ul className="telemetry-panel__legend">
            {legend.map((entry) => (
              <li key={entry.label}>
                <span
                  className={`f-chart__swatch f-chart__swatch--${entry.tone}${entry.dashed ? " f-chart__swatch--dash" : ""}`}
                  aria-hidden="true"
                />
                {entry.label}
              </li>
            ))}
          </ul>
        ) : null}
      </header>
      <p className="telemetry-panel__reading">
        <strong className={`telemetry-panel__value telemetry-panel__value--${tone}`}>{value}</strong>
        {detail ? <span className="telemetry-panel__detail">{detail}</span> : null}
      </p>
      {children}
    </section>
  );
}
