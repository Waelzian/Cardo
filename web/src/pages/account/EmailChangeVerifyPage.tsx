import { useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Button } from 'antd';
import { api, ApiError } from '../../api';
import AuthShell from '../../components/layout/AuthShell';
import StateView from '../../components/layout/StateView';

export default function EmailChangeVerifyPage() {
  const { token = '' } = useParams();
  const navigate = useNavigate();
  const [state, setState] = useState<'working' | 'ok' | 'failed'>('working');
  const [errorText, setErrorText] = useState('');

  useEffect(() => {
    let cancelled = false;

    api.account
      .verifyEmailChange(token)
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
      <AuthShell title="验证新邮箱">
        <StateView kind="loading" rows={3} columns={2} />
      </AuthShell>
    );
  }

  return (
    <AuthShell title="验证新邮箱">
      <StateView
        kind={state === 'ok' ? 'empty' : 'error'}
        title={state === 'ok' ? '邮箱已更新' : '验证链接不可用'}
        action={
          <Button type="primary" onClick={() => navigate(state === 'ok' ? '/account/profile' : '/login')}>
            {state === 'ok' ? '返回门户' : '前往登录'}
          </Button>
        }
      />
      {state === 'failed' && errorText ? <p className="panel-note">{errorText}</p> : null}
    </AuthShell>
  );
}
