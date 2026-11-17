import type { ReactNode } from 'react';
import { Button } from 'antd';
import {
  ExclamationCircleOutlined,
  InboxOutlined,
  LockOutlined,
} from '@ant-design/icons';

type Kind = 'loading' | 'empty' | 'error' | 'no-permission';

interface Props {
  kind: Kind;
  title?: string;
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

  const defaults: Record<Exclude<Kind, 'loading'>, { title: string; icon: ReactNode }> = {
    empty: {
      title: '还没有内容',
      icon: <InboxOutlined />,
    },
    error: {
      title: '没能读到数据。',
      icon: <ExclamationCircleOutlined />,
    },
    'no-permission': {
      title: '需要额外权限。',
      icon: <LockOutlined />,
    },
  };

  const meta = defaults[kind];

  return (
    <div className={isError ? 'state error' : 'state'}>
      <span className="state-icon" aria-hidden="true">
        {meta.icon}
      </span>
      <h2>{title ?? meta.title}</h2>
      {action ?? (isError && onRetry ? <Button onClick={onRetry}>重试</Button> : null)}
    </div>
  );
}
