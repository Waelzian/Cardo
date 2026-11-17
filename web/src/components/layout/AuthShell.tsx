import type { ReactNode } from 'react';

interface Props {
  title?: string;
  /** 副标题按零文案规则不再渲染，保留参数以兼容既有调用。 */
  subtitle?: string;
  children: ReactNode;
  footer?: ReactNode;
  wide?: boolean;
}

/** 认证、邀请、同意、设备激活等入口页的统一外壳：中性底上的单列白卡。 */
export default function AuthShell({ title, children, footer, wide }: Props) {
  return (
    <div className="auth-fluent">
      <main className={wide ? 'fauth-frame wide' : 'fauth-frame'}>
        <section className="fauth-card">
          <span className="fauth-brand" aria-hidden="true">
            <img src="/assets/logo-mc609.png" alt="" width={32} height={32} />
          </span>

          {title ? <h1 className="fauth-title">{title}</h1> : null}
          {children}
          {footer ? <div className="fauth-foot">{footer}</div> : null}
        </section>
      </main>
    </div>
  );
}
