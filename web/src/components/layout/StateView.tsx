import type { ReactNode } from 'react';
import { Button } from 'antd';

type Kind = 'loading' | 'empty' | 'error' | 'no-permission';

interface Props {
  kind: Kind;
  title?: string;
  description?: ReactNode;
  action?: ReactNode;
  onRetry?: () => void;
  rows?: number;
  columns?: number;
}

const widths = [28, 20, 16, 14, 12, 10];

/** 加载、空、错误、无权限四种状态的统一呈现。每种都必须有下一步。 */
export default function StateView({
  kind,
  title,
  description,
  action,
  onRetry,
  rows = 6,
  columns = 5,
}: Props) {
  if (kind === 'loading') {
    return (
      <div aria-busy="true" aria-live="polite">
        {Array.from({ length: rows }).map((_, rowIndex) => (
          <div className="skeleton-row" key={rowIndex}>
            {Array.from({ length: columns }).map((__, columnIndex) => (
              <div
                key={columnIndex}
                className="skeleton-bar"
                style={{ width: `${widths[columnIndex % widths.length]}%` }}
              />
            ))}
          </div>
        ))}
      </div>
    );
  }

  const isError = kind === 'error';

  const defaults: Record<Exclude<Kind, 'loading'>, { title: string; description: string }> = {
    empty: {
      title: '还没有内容',
      description: '创建第一条记录后，这里会显示它。',
    },
    error: {
      title: '没能读到数据',
      description: '可能是网络或数据库的问题，重试一次通常能恢复。',
    },
    'no-permission': {
      title: '这个页面需要额外权限',
      description: '让平台管理员在角色里给你加上，或换一个账号登录。',
    },
  };

  return (
    <div className={isError ? 'state error' : 'state'}>
      <div className="state-mark" aria-hidden="true" />
      <h3>{title ?? defaults[kind].title}</h3>
      <p>{description ?? defaults[kind].description}</p>
      {action ?? (isError && onRetry ? <Button onClick={onRetry}>重试</Button> : null)}
    </div>
  );
}
