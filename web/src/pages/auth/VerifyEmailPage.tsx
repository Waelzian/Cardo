import { useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Button } from 'antd';
import { api, ApiError } from '../../api';
import AuthShell from '../../components/layout/AuthShell';
import StateView from '../../components/layout/StateView';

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
      <AuthShell title="验证邮箱" subtitle="正在确认验证链接。">
        <StateView kind="loading" rows={3} columns={2} />
      </AuthShell>
    );
  }

  return (
    <AuthShell title="验证邮箱">
      <StateView
        kind={state === 'ok' ? 'empty' : 'error'}
        title={state === 'ok' ? '邮箱验证完成' : '验证链接不可用'}
        description={
          state === 'ok' ? '账号已激活，现在可以登录了。' : errorText || '链接可能已过期或已被使用。'
        }
        action={
          <Button type="primary" onClick={() => navigate('/login')}>
            前往登录
          </Button>
        }
      />
    </AuthShell>
  );
}
