export type EmptyIllustrationVariant = "nodes" | "apps" | "gateway" | "default";

const TITLES: Record<EmptyIllustrationVariant, string> = {
  nodes: "nodes",
  apps: "apps",
  gateway: "gateway",
  default: "default",
};

/** 空状态装饰插画：极简科技线稿，颜色全部取自主题变量。 */
export function EmptyIllustration({ variant = "default" }: { variant?: EmptyIllustrationVariant }) {
  return (
    <svg
      className="f-empty-illustration"
      viewBox="0 0 160 120"
      role="img"
      aria-hidden="true"
      focusable="false"
      data-variant={TITLES[variant]}
    >
      <defs>
        <linearGradient id={`empty-glow-${variant}`} x1="0" y1="0" x2="1" y2="1">
          <stop offset="0%" stopColor="var(--c-accent)" stopOpacity="0.28" />
          <stop offset="100%" stopColor="var(--c-accent)" stopOpacity="0.02" />
        </linearGradient>
      </defs>

      <circle className="f-empty-illustration__halo" cx="80" cy="60" r="46"
        fill={`url(#empty-glow-${variant})`} />
      <circle className="f-empty-illustration__orbit" cx="80" cy="60" r="46" />
      <circle className="f-empty-illustration__orbit f-empty-illustration__orbit--inner"
        cx="80" cy="60" r="34" />

      {variant === "nodes" ? <NodesGlyph /> : null}
      {variant === "apps" ? <AppsGlyph /> : null}
      {variant === "gateway" ? <GatewayGlyph /> : null}
      {variant === "default" ? <DefaultGlyph /> : null}
    </svg>
  );
}

function NodesGlyph() {
  return (
    <g className="f-empty-illustration__ink">
      <rect x="56" y="34" width="48" height="14" rx="3" />
      <rect x="56" y="53" width="48" height="14" rx="3" />
      <rect x="56" y="72" width="48" height="14" rx="3" />
      <circle className="f-empty-illustration__dot" cx="64" cy="41" r="2" />
      <circle className="f-empty-illustration__dot" cx="64" cy="60" r="2" />
      <circle className="f-empty-illustration__dot" cx="64" cy="79" r="2" />
      <path d="M74 41h22M74 60h22M74 79h22" pathLength={1} />
    </g>
  );
}

function AppsGlyph() {
  return (
    <g className="f-empty-illustration__ink">
      <rect x="52" y="36" width="24" height="18" rx="4" />
      <rect x="84" y="36" width="24" height="18" rx="4" />
      <rect x="52" y="66" width="24" height="18" rx="4" />
      <rect x="84" y="66" width="24" height="18" rx="4" />
      <path d="M64 45h32M64 75h32M76 45v30" className="f-empty-illustration__thin" pathLength={1} />
      <circle className="f-empty-illustration__dot" cx="64" cy="45" r="2.4" />
    </g>
  );
}

function GatewayGlyph() {
  return (
    <g className="f-empty-illustration__ink">
      <path d="M80 32l24 14v28L80 88 56 74V46z" pathLength={1} />
      <path d="M80 46l12 7v14l-12 7-12-7V53z" className="f-empty-illustration__thin" pathLength={1} />
      <path d="M40 60h16M104 60h16" pathLength={1} />
      <path d="M36 60l6-5M36 60l6 5M124 60l-6-5M124 60l-6 5" className="f-empty-illustration__arrow" pathLength={1} />
    </g>
  );
}

function DefaultGlyph() {
  return (
    <g className="f-empty-illustration__ink">
      <path d="M80 34l22 26-22 26-22-26z" pathLength={1} />
      <path d="M80 48l10 12-10 12-10-12z" className="f-empty-illustration__thin" pathLength={1} />
    </g>
  );
}
