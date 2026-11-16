import type { ReactNode } from 'react';

/** 页面容器：统一进入动效，路由切换时自动重播。 */
export default function Page({ children, className }: { children: ReactNode; className?: string }) {
  return <div className={className ? `page page-enter ${className}` : 'page page-enter'}>{children}</div>;
}
