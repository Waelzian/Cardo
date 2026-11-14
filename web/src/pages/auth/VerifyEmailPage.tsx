import { useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Button, Card, Result, Spin } from 'antd';
import { api, ApiError } from '../../api';

export default function VerifyEmailPage() {
  const { token = '' } = useParams();
  const navigate = useNavigate();
  const [state, setState] = useState<'working' | 'ok' | 'failed'>('working');
  const [errorText, setErrorText] = useState('');

  useEffect(() => {
    let cancelled = false;

    api
      .verifyEmail(token)
      .then(() => {
        if (!cancelled) {
          setState('ok');
        }
      })
      .catch((error: unknown) => {
        if (!cancelled) {
          setErrorText(error instanceof ApiError ? error.message : '验证失败，请稍后重试。');
          setState('failed');
        }
      });

    return () => {
      cancelled = true;
    };
  }, [token]);

  if (state === 'working') {
    return (
      <div className="centered-page">
        <Spin size="large" tip="正在验证邮箱" />
      </div>
    );
  }

  return (
    <div className="centered-page">
      <Card className="auth-card">
        {state === 'ok' ? (
          <Result
            status="success"
            title="邮箱验证完成"
            subTitle="账号已激活，现在可以登录了。"
            extra={
              <Button type="primary" onClick={() => navigate('/login')}>
                前往登录
              </Button>
            }
          />
        ) : (
          <Result
            status="warning"
            title="验证链接不可用"
            subTitle={errorText || '链接可能已过期或已被使用。'}
            extra={
              <Button type="primary" onClick={() => navigate('/login')}>
                前往登录
              </Button>
            }
          />
        )}
      </Card>
    </div>
  );
}
