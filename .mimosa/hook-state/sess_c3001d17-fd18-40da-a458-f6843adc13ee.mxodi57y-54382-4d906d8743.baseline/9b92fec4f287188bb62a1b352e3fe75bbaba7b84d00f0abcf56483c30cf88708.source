import type { CSSProperties } from "react";
import type { ReactNode } from "react";
import { ArrowUpRight } from "lucide-react";
import { Link } from "react-router-dom";
import { CountUp } from "@/shared/components/ui/CountUp";

export type SituationTone = "neutral" | "ok" | "warn" | "danger";

/** 概览态势卡：信号条 + 主读数 + 动态副指标，可跳转。index 用于网格的进场错帧。 */
export function SituationCard({ label, value, hint, tone = "neutral", to, index }: {
  label: string;
  value: number;
  hint: string;
  tone?: SituationTone;
  to?: string;
  index: number;
}) {
  const style = { "--m-i": index } as CSSProperties;

  const body = (
    <>
      <span className="overview-situation__label">{label}</span>
      <b className="overview-situation__value">
        <CountUp value={value} name={`overview:${label}`} />
      </b>
      <small className="overview-situation__hint">{hint}</small>
      {to ? <ArrowUpRight className="overview-situation__arrow" size={16} strokeWidth={1.75} aria-hidden="true" /> : null}
    </>
  );

  return to
    ? <Link className="overview-situation__card" data-tone={tone} to={to} style={style}>{body}</Link>
    : <div className="overview-situation__card" data-tone={tone} style={style}>{body}</div>;
}

/** 页面形状的加载态：一排态势卡 + 三列分区。 */
export function OverviewSkeleton({ label }: { label: string }) {
  return (
    <div className="f-skeleton" role="status">
      <span className="sr-only">{label}</span>
      <div aria-hidden="true">
        <div className="f-skel-summary">
          {Array.from({ length: 4 }, (_, cell) => (
            <div className="f-skel-summary__cell" key={cell}>
              <span className="f-skel-bar" />
              <span className="f-skel-bar f-skel-bar--soft" />
            </div>
          ))}
        </div>
        <div className="overview-grid">
          {Array.from({ length: 3 }, (_, section) => (
            <div className="overview-skel-section" key={section}>
              <span className="f-skel-bar overview-skel-section__title" />
              <div className="f-skel-list">
                {Array.from({ length: 4 }, (_, row) => (
                  <div className="f-skel-list__row" key={row}>
                    <span className="f-skel-bar" />
                    <span className="f-skel-bar f-skel-bar--soft" />
                  </div>
                ))}
              </div>
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}

export function OverviewRow({ label, value, suffix, to }: {
  label: string;
  value: number;
  suffix?: string;
  to?: string;
}) {
  const content = (
    <>
      <span>{label}</span>
      <b><CountUp value={value} name={`overview-row:${label}`} />{suffix ? <em>{suffix}</em> : null}</b>
    </>
  );

  return to
    ? <Link className="overview-row" to={to}>{content}</Link>
    : <div className="overview-row">{content}</div>;
}

export function MetaItem({ label, value }: { label: string; value: ReactNode }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd>{value}</dd>
    </div>
  );
}

/** 版本号：语义版本在前，构建哈希取前 12 位以等宽字体跟随，完整值放在 title 里。 */
export function BuildVersion({ value }: { value: string }) {
  const cut = value.indexOf("+");
  if (cut < 0) return <>{value}</>;

  const build = value.slice(cut + 1);
  return (
    <span className="overview-version" title={value}>
      {value.slice(0, cut)}
      {build ? <code>+{build.slice(0, 12)}</code> : null}
    </span>
  );
}
