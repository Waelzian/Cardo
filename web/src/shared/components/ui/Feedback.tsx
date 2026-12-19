import type { CSSProperties, ReactNode } from "react";
import { EmptyIllustration, type EmptyIllustrationVariant } from "./EmptyIllustration";
import "./FocusControls.css";
import "./EmptyIllustration.css";
import "./StatusBadge.css";

export type StatusBadgeProps = {
  tone?: "neutral" | "success" | "warning" | "danger" | "info";
  /** 真正的实时状态（在线 / 运行中 / 录制）：圆点带 2.4s 外圈脉冲。 */
  live?: boolean;
  children: ReactNode;
};

export function StatusBadge({ tone = "neutral", live = false, children }: StatusBadgeProps) {
  return (
    <span className={`f-status-badge f-status-badge--${tone}${live ? " f-status-badge--live" : ""}`}>
      {/* key 绑定语义：语义变化时圆点重新挂载，播一次“点亮”。 */}
      <i className="f-status-badge__dot" key={tone} aria-hidden="true" />
      <span className="f-status-badge__label">{children}</span>
    </span>
  );
}

export type TagProps = {
  tone?: "neutral" | "info" | "accent";
  mono?: boolean;
  title?: string;
  children: ReactNode;
};

/** 无状态圆点的通用元信息标签（角色、协议、节点标签等）。 */
export function Tag({ tone = "neutral", mono = false, title, children }: TagProps) {
  return (
    <span
      className={`f-tag f-tag--${tone}${mono ? " f-tag--mono" : ""}`}
      title={title}
    >
      {children}
    </span>
  );
}

export type EmptyStateProps = {
  title: ReactNode;
  description?: ReactNode;
  action?: ReactNode;
  headingLevel?: 1 | 2;
  /** 展示矢量插画；传变体名使用内置线稿，传节点可完全自定义。 */
  illustration?: EmptyIllustrationVariant | ReactNode;
  /** 嵌在浮层或另一块内容板里时去掉板壳，只留文字。 */
  plain?: boolean;
};

export function EmptyState({
  title,
  description,
  action,
  headingLevel = 2,
  illustration,
  plain = false,
}: EmptyStateProps) {
  const Heading = headingLevel === 1 ? "h1" : "h2";
  const art = typeof illustration === "string"
    ? <EmptyIllustration variant={illustration as EmptyIllustrationVariant} />
    : illustration ?? null;

  return (
    <div className={plain ? "f-empty-state f-empty-state--plain m-enter" : "f-empty-state m-enter"}>
      {art != null && <div className="f-empty-state__art">{art}</div>}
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
  const style = { "--c-skel-cols": columns } as CSSProperties;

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
  const style = { "--c-skel-form-cols": columns } as CSSProperties;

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
