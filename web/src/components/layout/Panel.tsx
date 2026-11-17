import type { ReactNode } from 'react';

interface Props {
  title?: ReactNode;
  extra?: ReactNode;
  children: ReactNode;
  flush?: boolean;
  className?: string;
}

/** 内容分区：1px 边框 + 20px 内边距，不嵌套、不加阴影。无标题时是一块素面白板。 */
export default function Panel({ title, extra, children, flush, className }: Props) {
  const headless = !title && !extra;
  const classes = ['section', headless ? 'section-plain' : '', className ?? ''].filter(Boolean).join(' ');

  return (
    <section className={classes}>
      {headless ? null : (
        <div className="section-head">
          {title ? <h2 className="section-title">{title}</h2> : <span />}
          {extra ? <div className="section-extra">{extra}</div> : null}
        </div>
      )}
      <div className={flush ? 'section-body flush' : 'section-body'}>{children}</div>
    </section>
  );
}
