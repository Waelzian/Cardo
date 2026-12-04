import { ArrowUpRight } from "lucide-react";
import type { ReactNode } from "react";
import { Link } from "react-router-dom";

export function SummaryItem({ label, value }: { label: string; value: ReactNode }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd>{value}</dd>
    </div>
  );
}

/** Page-shaped loading state: summary strip plus three section stacks. */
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
      <b>{value}{suffix ? <em>{suffix}</em> : null}</b>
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

export function QuickLink({ to, label }: { to: string; label: string }) {
  return (
    <Link className="overview-chip" to={to}>
      {label}<ArrowUpRight size={14} aria-hidden="true" />
    </Link>
  );
}

/** 账户页在 IdP origin，面板内只能用顶层外链。 */
export function ExternalQuickLink({ href, label }: { href: string; label: string }) {
  return (
    <a className="overview-chip" href={href}>
      {label}<ArrowUpRight size={14} aria-hidden="true" />
    </a>
  );
}
