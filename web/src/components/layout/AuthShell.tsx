import type { ReactNode } from 'react';
import Brand from './Brand';

interface Props {
  title?: string;
  subtitle?: string;
  children: ReactNode;
  footer?: ReactNode;
  wide?: boolean;
}

/** 认证、邀请、同意、设备激活等入口页的统一外壳。 */
export default function AuthShell({ title, subtitle, children, footer, wide }: Props) {
  return (
    <div className="auth-shell">
      <aside className="auth-brand">
        <span className="auth-glow" aria-hidden="true" />

        <div className="auth-brand-top">
          <Brand link={false} />
          <span className="auth-brand-label">通行证</span>
        </div>

        <div className="auth-brand-main">
          <span className="auth-halo" aria-hidden="true" />
          <h1 className="auth-tagline">
            探索前沿科技的
            <br />
            统一通行证
          </h1>
          <p className="auth-lede">
            只需一个账号，即可安全访问 MC609 旗下的各类技术体验、
            <br />
            学习工具与社区服务，并随时管理你的个人数据授权。
          </p>
        </div>

        <div className="auth-route" aria-hidden="true">
          <span className="auth-route-line" />
          <span className="auth-route-stop" />
          <span className="auth-route-stop end" />
        </div>
      </aside>

      <main className="auth-panel">
        <div className={wide ? 'auth-card wide page-enter' : 'auth-card page-enter'}>
          {title ? <h1 className="auth-card-title">{title}</h1> : null}
          {subtitle ? <p className="auth-card-sub">{subtitle}</p> : null}
          {children}
          {footer ? <div className="auth-card-foot">{footer}</div> : null}
        </div>
      </main>
    </div>
  );
}
