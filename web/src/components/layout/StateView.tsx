import type { ReactNode } from 'react';
import { Button } from 'antd';
import {
  ExclamationCircleOutlined,
  InboxOutlined,
  LockOutlined,
} from '@ant-design/icons';
import Skeleton, { type SkeletonVariant } from './Skeleton';

type Kind = 'loading' | 'empty' | 'error' | 'no-permission';

interface Props {
  kind: Kind;
  title?: string;
  action?: ReactNode;
  onRetry?: () => void;
  /** loading：骨架版式，按页面真实排版选择，见 Skeleton.tsx 的对应表。 */
  variant?: SkeletonVariant;
  /** loading：table 版式的数据行数。 */
  rows?: number;
  /** loading：form 版式是否包进 Panel 卡（个人资料页）。 */
  framed?: boolean;
}

/** 加载、空、错误、无权限四种状态的统一呈现。每种都必须有下一步。 */
export default function StateView({
  kind,
  title,
  action,
  onRetry,
  variant,
  rows,
  framed,
}: Props) {
  if (kind === 'loading') {
    return (
      <div aria-busy="true" aria-live="polite">
        <Skeleton variant={variant ?? 'table'} rows={rows} framed={framed} />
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
