import type { TopologyKind } from "./topologyTypes";

const GAUGE_CIRCUMFERENCE = 2 * Math.PI * 6.2;

/**
 * 拓扑节点矢量图标：四层各一套精密工程风几何图形。
 * 基础线用 `currentColor`（随日/夜主题的 ink 变量），强调层用 `--c-accent`，
 * 负载环与状态点由节点 CSS 变量着色。
 */
export function TopologyGlyph({ kind, load }: { kind: TopologyKind; load?: number | null }) {
  const value = load == null ? 0 : Math.max(0, Math.min(100, load));
  const dash = (value / 100) * GAUGE_CIRCUMFERENCE;

  return (
    <svg
      className={`topo-glyph topo-glyph--${kind}`}
      viewBox="0 0 48 48"
      width="40"
      height="40"
      aria-hidden="true"
      focusable="false"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.35"
      strokeLinecap="round"
      strokeLinejoin="round"
    >
      {kind === "entry" ? <EntryGlyph /> : null}
      {kind === "gateway" ? <GatewayGlyph /> : null}
      {kind === "server" ? <ServerGlyph dash={dash} /> : null}
      {kind === "app" ? <AppGlyph /> : null}
      {kind === "more" ? <MoreGlyph /> : null}
    </svg>
  );
}

/** 入口层：公网球体 + 外送箭头。 */
function EntryGlyph() {
  return (
    <g>
      <circle className="topo-glyph__soft" cx="24" cy="24" r="17" strokeDasharray="1.5 4.5" />
      <circle cx="24" cy="24" r="11.5" />
      <ellipse className="topo-glyph__soft" cx="24" cy="24" rx="5" ry="11.5" />
      <path className="topo-glyph__soft" d="M13.4 20h21.2M12.9 24h22.2M13.4 28h21.2" />
      <path className="topo-glyph__accent" d="M35 24h8.5M40.3 20.8 43.5 24l-3.2 3.2" />
    </g>
  );
}

/** 网关层：棱镜外壳 + 路由分叉光束。 */
function GatewayGlyph() {
  return (
    <g>
      <path d="M24 5 39 13.5v21L24 43 9 34.5v-21Z" />
      <path className="topo-glyph__soft" d="M24 13.5 33 24l-9 10.5L15 24Z" />
      <path className="topo-glyph__accent" d="M24 5v8.5M24 34.5V43" />
      <circle className="topo-glyph__dot" cx="24" cy="24" r="1.6" />
    </g>
  );
}

/** 节点层：机架 + 实时负载环。 */
function ServerGlyph({ dash }: { dash: number }) {
  return (
    <g>
      <rect x="7" y="9" width="25" height="30" rx="2" />
      <path className="topo-glyph__soft" d="M11 15h17M11 22h17M11 29h17" />
      <path className="topo-glyph__accent" d="M11 34h12" />
      <circle className="topo-glyph__dot" cx="28" cy="15" r="1.1" />
      <circle className="topo-glyph__dot" cx="28" cy="22" r="1.1" />
      <circle className="topo-glyph__dot" cx="28" cy="29" r="1.1" />
      <g transform="rotate(-90 37 13)">
        <circle className="topo-glyph__soft" cx="37" cy="13" r="6.2" />
        <circle
          className="topo-glyph__gauge"
          cx="37"
          cy="13"
          r="6.2"
          strokeWidth="2"
          strokeDasharray={`${dash.toFixed(2)} ${GAUGE_CIRCUMFERENCE.toFixed(2)}`}
        />
      </g>
    </g>
  );
}

/** 应用层：容器立方体 + 角标。 */
function AppGlyph() {
  return (
    <g>
      <path d="M24 8 35 14.4v12.2L24 33 13 26.6V14.4Z" />
      <path className="topo-glyph__soft" d="M13 14.4 24 21l11-6.6M24 21v12" />
      <circle className="topo-glyph__dot" cx="24" cy="16" r="1.4" />
      <path className="topo-glyph__accent" d="M8 19v-7h7M40 19v-7h-7" />
    </g>
  );
}

/** 聚合层：叠置的三层棱片，表示被折叠的同类节点。 */
function MoreGlyph() {
  return (
    <g>
      <path d="M24 7 36 13.5 24 20 12 13.5Z" />
      <path className="topo-glyph__soft" d="M12 21 24 27.5 36 21" />
      <path className="topo-glyph__soft" d="M12 28.5 24 35 36 28.5" opacity="0.55" />
    </g>
  );
}
