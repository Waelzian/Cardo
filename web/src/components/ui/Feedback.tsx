import type { CSSProperties, ReactNode } from "react";
import "./FocusControls.css";

export type StatusBadgeProps = {
  tone?: "neutral" | "success" | "warning" | "danger" | "info";
  children: ReactNode;
};

export function StatusBadge({ tone = "neutral", children }: StatusBadgeProps) {
  return <span className={`f-status-badge f-status-badge--${tone}`}>{children}</span>;
}

export type EmptyStateProps = {
  title: ReactNode;
  description?: ReactNode;
  action?: ReactNode;
  headingLevel?: 1 | 2;
};

export function EmptyState({ title, description, action, headingLevel = 2 }: EmptyStateProps) {
  const Heading = headingLevel === 1 ? "h1" : "h2";

  return (
    <div className="f-empty-state">
      <Heading className="f-empty-state__title">{title}</Heading>
      {description != null && <div className="f-empty-state__description">{description}</div>}
      {action != null && <div className="f-empty-state__action">{action}</div>}
    </div>
  );
}

function SkeletonFrame({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="f-skeleton" role="status">
      <span className="sr-only">{label}</span>
      <div aria-hidden="true">{children}</div>
    </div>
  );
}

function Bars({ count }: { count: number }) {
  return <>{Array.from({ length: count }, (_, index) => <span className="f-skel-bar" key={index} />)}</>;
}

export type SkeletonProps = { label: string };

/** Index tables: header band plus two-line record rows. */
export function TableSkeleton({ label, rows = 5, columns = 5 }: SkeletonProps & { rows?: number; columns?: number }) {
  const style = { "--f-skel-cols": columns } as CSSProperties;

  return (
    <SkeletonFrame label={label}>
      <div className="f-skel-table" style={style}>
        <div className="f-skel-table__head"><Bars count={columns} /></div>
        {Array.from({ length: rows }, (_, row) => (
          <div className="f-skel-table__row" key={row}>
            {Array.from({ length: columns }, (_, column) => (
              <div
                className={`f-skel-table__cell${column === 0 ? " f-skel-table__cell--record" : ""}`}
                key={column}
              >
                <span className="f-skel-bar" />
                {column === 0 && <span className="f-skel-bar f-skel-bar--soft" />}
              </div>
            ))}
          </div>
        ))}
      </div>
    </SkeletonFrame>
  );
}

/** Summary strips: label and figure per cell. */
export function SummarySkeleton({ label, cells = 4 }: SkeletonProps & { cells?: number }) {
  return (
    <SkeletonFrame label={label}>
      <div className="f-skel-summary">
        {Array.from({ length: cells }, (_, cell) => (
          <div className="f-skel-summary__cell" key={cell}>
            <span className="f-skel-bar" />
            <span className="f-skel-bar f-skel-bar--soft" />
          </div>
        ))}
      </div>
    </SkeletonFrame>
  );
}

/** Form workspaces and dialogs: label over a control outline. */
export function FormSkeleton({ label, fields = 4, columns = 2 }: SkeletonProps & { fields?: number; columns?: number }) {
  const style = { "--f-skel-form-cols": columns } as CSSProperties;

  return (
    <SkeletonFrame label={label}>
      <div className="f-skel-form" style={style}>
        {Array.from({ length: fields }, (_, field) => (
          <div className="f-skel-field" key={field}>
            <span className="f-skel-bar" />
            <span className="f-skel-field__control" />
          </div>
        ))}
      </div>
    </SkeletonFrame>
  );
}

/** Account lists and section rows: label on the left, figure on the right. */
export function ListSkeleton({ label, rows = 4 }: SkeletonProps & { rows?: number }) {
  return (
    <SkeletonFrame label={label}>
      <div className="f-skel-list">
        {Array.from({ length: rows }, (_, row) => (
          <div className="f-skel-list__row" key={row}>
            <span className="f-skel-bar" />
            <span className="f-skel-bar f-skel-bar--soft" />
          </div>
        ))}
      </div>
    </SkeletonFrame>
  );
}

/** Record details: back control, title, meta grid and section rows. */
export function DetailSkeleton({ label, rows = 4 }: SkeletonProps & { rows?: number }) {
  return (
    <SkeletonFrame label={label}>
      <div className="f-skel-detail">
        <span className="f-skel-bar f-skel-bar--soft f-skel-detail__back" />
        <span className="f-skel-bar f-skel-detail__title" />
        <div className="f-skel-detail__meta">
          {Array.from({ length: 4 }, (_, meta) => (
            <span key={meta}>
              <span className="f-skel-bar" />
              <span className="f-skel-bar f-skel-bar--soft" />
            </span>
          ))}
        </div>
        <div className="f-skel-list">
          {Array.from({ length: rows }, (_, row) => (
            <div className="f-skel-list__row" key={row}>
              <span className="f-skel-bar" />
              <span className="f-skel-bar f-skel-bar--soft" />
            </div>
          ))}
        </div>
      </div>
    </SkeletonFrame>
  );
}
