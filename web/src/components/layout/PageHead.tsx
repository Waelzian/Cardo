import type { ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { ArrowLeftOutlined } from '@ant-design/icons';

interface Props {
  title: ReactNode;
  actions?: ReactNode;
  backTo?: string;
}

/** 页面头：返回按钮 + 标题 + 主操作。没有副标题、站号与说明句。 */
export default function PageHead({ title, actions, backTo }: Props) {
  const navigate = useNavigate();

  return (
    <header className="page-head">
      {backTo ? (
        <button type="button" className="page-back" aria-label="返回" onClick={() => navigate(backTo)}>
          <ArrowLeftOutlined />
        </button>
      ) : null}

      <h1 className="page-title">{title}</h1>
      {actions ? <div className="page-actions">{actions}</div> : null}
    </header>
  );
}
