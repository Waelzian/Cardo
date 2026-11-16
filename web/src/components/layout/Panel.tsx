import type { ReactNode } from 'react';

interface Props {
  title?: ReactNode;
  extra?: ReactNode;
  children: ReactNode;
  flush?: boolean;
  className?: string;
}

/** 内容分区：1px 边框 + 24px 内边距，不嵌套、不加阴影。 */
export default function Panel({ title, extra, children, flush, className }: Props) {
  return (
    <section className={className ? `section ${className}` : 'section'}>
      {title || extra ? (
        <div className="section-head">
          {title ? <h2 className="section-title">{title}</h2> : <span />}
          {extra ? <div className="section-extra">{extra}</div> : null}
        </div>
      ) : null}
      <div className={flush ? 'section-body flush' : 'section-body'}>{children}</div>
    </section>
  );
}
