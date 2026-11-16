import type { ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { ArrowLeftOutlined } from '@ant-design/icons';

interface Props {
  title: string;
  /** 站号，如 C-02；用于在沟通中直接指代页面。 */
  code?: string;
  /** 事实句，不是功能说明。 */
  description?: ReactNode;
  actions?: ReactNode;
  backTo?: string;
}

/** 站牌页头：站点记号 + 页面名 + 站号 + 事实句，用 1px 规则线与内容分隔。 */
export default function StationHead({ title, code, description, actions, backTo }: Props) {
  const navigate = useNavigate();

  return (
    <header className="station">
      <div className="station-line">
        {backTo ? (
          <button type="button" className="station-back" aria-label="返回" onClick={() => navigate(backTo)}>
            <ArrowLeftOutlined />
          </button>
        ) : null}

        <h1>{title}</h1>
        {code ? <span className="station-code">{code}</span> : null}
        {actions ? <div className="station-actions">{actions}</div> : null}
      </div>

      {description ? <p className="station-fact">{description}</p> : null}
    </header>
  );
}
