import type { ReactNode } from "react";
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

export type SkeletonProps = { label: string; lines?: number };

export function Skeleton({ label, lines = 3 }: SkeletonProps) {
  return (
    <div className="f-skeleton" role="status">
      <span className="f-skeleton__label">{label}</span>
      <div className="f-skeleton__lines" aria-hidden="true">
        {Array.from({ length: lines }, (_, index) => <span className="f-skeleton__line" key={index} />)}
      </div>
    </div>
  );
}
