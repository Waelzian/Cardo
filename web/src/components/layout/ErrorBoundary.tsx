import React from 'react';
import { Button } from 'antd';
import { ExclamationCircleOutlined } from '@ant-design/icons';

interface State {
  error: Error | null;
}

/** 渲染异常兜底：任何页面抛错都落到带动作的状态页，不白屏。 */
export default class ErrorBoundary extends React.Component<
  { children: React.ReactNode },
  State
> {
  state: State = { error: null };

  static getDerivedStateFromError(error: Error): State {
    return { error };
  }

  componentDidCatch(error: Error) {
    console.error('[mc609-web] 渲染异常', error);
  }

  render() {
    if (!this.state.error) {
      return this.props.children;
    }

    return (
      <div className="centered-page">
        <div className="state error">
          <span className="state-icon" aria-hidden="true">
            <ExclamationCircleOutlined />
          </span>
          <h2>页面没有完成。</h2>
          <Button onClick={() => window.location.reload()}>重新加载</Button>
        </div>
      </div>
    );
  }
}
