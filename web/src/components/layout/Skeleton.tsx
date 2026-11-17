import type { CSSProperties, ReactNode } from 'react';

/**
 * 按版式分变体的加载骨架：每个变体复用对应页面真实的容器与栅格，
 * 使加载态与最终内容对位，而不是通用的横条堆。
 *
 * variant 与页面的对应关系：
 * - table    列表页（用户、客户端、资源、用户组、角色、签名密钥）
 * - overview 概览页（状态读数条 + 最近用户表格 + 平台信息侧栏）
 * - detail   详情页（左侧 Tabs + 表单，右侧元数据与操作面板）
 * - form     设置卡与个人资料（节标题 + 分隔线 + 标签在上控件在下）
 * - portal   安全中心（hero 横带 + 安全卡栈 + 登录设备表格）
 * - list     已授权客户端（Panel 栈 + scope 行）
 * - auth     入口页（注册、邀请、同意、设备激活、邮箱验证）
 */
export type SkeletonVariant =
  | 'table'
  | 'overview'
  | 'detail'
  | 'form'
  | 'portal'
  | 'list'
  | 'auth';

interface Props {
  variant: SkeletonVariant;
  /** table 变体的数据行数 */
  rows?: number;
  /** form 变体：包进两张 Panel 卡（个人资料页的卡片栈版式） */
  framed?: boolean;
}

interface BarProps {
  width: number | string;
  mod?: string;
  style?: CSSProperties;
}

/** 骨架条：width 决定占位比例，mod 决定形状（sm/lg/title/input/btn/switch/pill/dot/w）。 */
function Bar({ width, mod, style }: BarProps) {
  return <span className={mod ? `sk-bar ${mod}` : 'sk-bar'} style={{ width, ...style }} />;
}

/** 带标题栏的内容卡，复用真实 Panel（section）的容器样式。 */
function SkSection({
  title,
  extra,
  tag,
  flush,
  children,
}: {
  title: number;
  extra?: number;
  tag?: boolean;
  flush?: boolean;
  children: ReactNode;
}) {
  return (
    <section className="section">
      <div className="section-head">
        {tag ? (
          <span className="sk-headtitle">
            <Bar width={title} mod="title" />
            <Bar width={48} mod="pill" />
          </span>
        ) : (
          <Bar width={title} mod="title" />
        )}
        {extra ? <Bar width={extra} mod="sm" /> : null}
      </div>
      <div className={flush ? 'section-body flush' : 'section-body'}>{children}</div>
    </section>
  );
}

/** 一组「标签在上、控件在下」的表单字段占位。 */
function Field({
  label,
  control,
}: {
  label: number;
  control: 'input' | 'switch' | ReactNode;
}) {
  return (
    <div className="sk-fgroup">
      <Bar width={label} mod="sm" />
      {control === 'input' ? <Bar width={200} mod="input" /> : null}
      {control === 'switch' ? <Bar width={40} mod="switch" /> : null}
      {control !== 'input' && control !== 'switch' ? control : null}
    </div>
  );
}

type ColumnCount = 5 | 6;

const HEAD_WIDTHS: Record<ColumnCount, number[]> = {
  6: [64, 44, 56, 72, 48, 64],
  5: [88, 44, 56, 72, 72],
};

/** 表格骨架：列节奏对应真实表格的首列双行、文本列、状态点列、标签列与时间列。 */
function TableSkeleton({ rows, columns }: { rows: number; columns: ColumnCount }) {
  return (
    <div className={`table-wrap sk-table${columns === 5 ? ' cols-5' : ''}`}>
      <div className="sk-thead">
        {HEAD_WIDTHS[columns].map((w, i) => (
          <Bar key={i} width={w} mod="sm" />
        ))}
      </div>
      {Array.from({ length: rows }).map((_, rowIndex) => {
        const main = 58 + (rowIndex % 3) * 8;
        return (
          <div className="sk-trow" key={rowIndex}>
            <span className="sk-lines">
              <Bar width={`${main}%`} />
              <Bar width={`${Math.round(main * 0.6)}%`} mod="sm" />
            </span>
            <Bar width="78%" />
            <span className="sk-dotted">
              <Bar width={6} mod="dot" />
              <Bar width="52%" />
            </span>
            <Bar width="66%" />
            {columns === 6 ? <Bar width={48} mod="pill" /> : <Bar width="60%" />}
            <Bar width="70%" mod="sm" />
          </div>
        );
      })}
    </div>
  );
}

function MetaSkeleton({ rows }: { rows: number }) {
  return (
    <ul className="meta-list">
      {Array.from({ length: rows }).map((_, i) => (
        <li className="meta-row" key={i}>
          <Bar width={56} mod="sm" />
          <Bar width={`${38 - (i % 3) * 6}%`} mod="sm" />
        </li>
      ))}
    </ul>
  );
}

/** 概览：状态读数条 + 左表格面板 + 右平台信息侧栏。 */
function OverviewSkeleton() {
  return (
    <>
      <div className="status-strip">
        {[56, 72, 64, 48].map((w, i) => (
          <div className="status-readout" key={i}>
            <Bar width={48} mod="sm" />
            <Bar width={w} mod="lg" />
          </div>
        ))}
      </div>
      <div className="overview-grid">
        <SkSection title={112} extra={56} flush>
          <TableSkeleton rows={4} columns={5} />
        </SkSection>
        <aside className="detail-aside">
          <SkSection title={72}>
            <MetaSkeleton rows={5} />
          </SkSection>
        </aside>
      </div>
    </>
  );
}

/** 详情：左侧 Tabs + 表单，右侧元数据面板与操作面板。 */
function DetailSkeleton() {
  return (
    <div className="detail-grid">
      <section className="section">
        <div className="sk-tabs">
          <Bar width={72} />
          <Bar width={88} />
          <Bar width={52} />
        </div>
        <div className="section-body">
          <div className="sk-form">
            <Field label={88} control="input" />
            <Field label={104} control="input" />
            <Field label={72} control="switch" />
            <div className="sk-faction">
              <Bar width={96} mod="btn" />
            </div>
          </div>
        </div>
      </section>
      <aside className="detail-aside">
        <SkSection title={56}>
          <MetaSkeleton rows={6} />
        </SkSection>
        <SkSection title={72}>
          <Bar width="88%" mod="sm" />
          <div className="sk-faction">
            <Bar width={112} mod="btn" />
          </div>
        </SkSection>
      </aside>
    </div>
  );
}

/** 设置卡：节标题 + 分隔线 + 字段组，末尾保存按钮。 */
function FormSkeleton({ framed }: { framed: boolean }) {
  const body = (
    <>
      <Bar width={64} mod="title" />
      <div className="sk-fdivider" />
      <Field label={88} control="input" />
      <div className="sk-frow">
        <Field label={104} control="switch" />
        <Field label={88} control="switch" />
      </div>
      <Bar width={88} mod="title" style={{ marginTop: 24 }} />
      <div className="sk-fdivider" />
      <Field label={120} control={<Bar width={260} mod="input" />} />
      <div className="sk-frow">
        <Field label={112} control={<Bar width={140} mod="input" />} />
        <Field label={104} control={<Bar width={140} mod="input" />} />
      </div>
    </>
  );

  if (!framed) {
    return (
      <div className="sk-form">
        {body}
        <div className="sk-faction">
          <Bar width={128} mod="btn" />
        </div>
      </div>
    );
  }

  return (
    <div className="stack">
      <SkSection title={56}>
        <div className="sk-form narrow">
          <Field label={72} control="input" />
          <Field label={88} control="input" />
          <div className="sk-faction">
            <Bar width={96} mod="btn" />
          </div>
        </div>
      </SkSection>
      <SkSection title={88}>
        <div className="sk-form narrow">
          <Bar width="72%" mod="sm" />
          <div className="sk-fgroup" style={{ marginTop: 16 }}>
            <Bar width={80} mod="sm" />
            <Bar width="100%" mod="input" />
          </div>
          <div className="sk-faction">
            <Bar width={96} mod="btn" />
          </div>
        </div>
      </SkSection>
    </div>
  );
}

/** 安全中心：hero 横带（白色占位条）+ 安全卡栈 + 登录设备表格。 */
function PortalSkeleton() {
  return (
    <>
      <section className="portal-hero">
        <div className="portal-hero-card">
          <Bar width={168} mod="w lg" style={{ marginBottom: 28, display: 'block' }} />
          <div className="portal-hero-facts">
            {[88, 64, 72].map((w, i) => (
              <div className="portal-fact" key={i}>
                <Bar width={64} mod="w sm" />
                <Bar width={w} mod="w lg" />
              </div>
            ))}
          </div>
        </div>
      </section>
      <div className="stack">
        <SkSection title={80}>
          <div className="sk-form narrow">
            <Field label={88} control={<Bar width={280} mod="input" />} />
            <Field label={72} control={<Bar width={280} mod="input" />} />
            <div className="sk-faction">
              <Bar width={120} mod="btn" />
            </div>
          </div>
        </SkSection>
        <SkSection title={96}>
          <div className="sk-frow">
            <Field label={88} control="switch" />
            <Field label={104} control="switch" />
          </div>
        </SkSection>
        <SkSection title={88} extra={40} flush>
          <TableSkeleton rows={3} columns={5} />
        </SkSection>
      </div>
    </>
  );
}

/** 已授权客户端：Panel 栈，标题 + 预授权胶囊 + clientId，scope 行列表。 */
function ListSkeleton() {
  return (
    <div className="stack">
      {[0, 1].map((panel) => (
        <SkSection key={panel} title={128} extra={96} tag={panel === 0}>
          <div className="scope-rows">
            {[44, 56, 38].map((w, i) => (
              <div className="scope-row" key={i}>
                <Bar width={`${w}%`} />
                <Bar width={64} mod="sm" />
                <Bar width={44} mod="sm" />
              </div>
            ))}
          </div>
        </SkSection>
      ))}
    </div>
  );
}

/** 入口页：居中窄卡的标题、字段组与主按钮。 */
function AuthSkeleton() {
  return (
    <div className="sk-form sk-auth">
      <Field label={64} control={<Bar width="100%" mod="input" />} />
      <Field label={72} control={<Bar width="100%" mod="input" />} />
      <Field label={80} control={<Bar width="100%" mod="input" />} />
      <div className="sk-faction">
        <Bar width="100%" mod="btn" />
      </div>
    </div>
  );
}

export default function Skeleton({ variant, rows = 6, framed = false }: Props) {
  let content: ReactNode;
  switch (variant) {
    case 'overview':
      content = <OverviewSkeleton />;
      break;
    case 'detail':
      content = <DetailSkeleton />;
      break;
    case 'form':
      content = <FormSkeleton framed={framed} />;
      break;
    case 'portal':
      content = <PortalSkeleton />;
      break;
    case 'list':
      content = <ListSkeleton />;
      break;
    case 'auth':
      content = <AuthSkeleton />;
      break;
    default:
      content = <TableSkeleton rows={rows} columns={6} />;
  }

  return <div aria-hidden="true">{content}</div>;
}
