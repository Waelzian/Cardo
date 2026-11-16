import { useNavigate } from 'react-router-dom';
import { Alert, App as AntApp, Button } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import { useAccountSecurity, useSession } from '../../hooks';
import TotpCard from '../../components/account/TotpCard';
import PasskeyCard from '../../components/account/PasskeyCard';
import SessionTable from '../../components/SessionTable';
import Page from '../../components/layout/Page';
import Panel from '../../components/layout/Panel';
import StateView from '../../components/layout/StateView';
import { formatDateTime } from '../../lib/format';

function scrollTo(id: string) {
  const reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  document.getElementById(id)?.scrollIntoView({ behavior: reduced ? 'auto' : 'smooth', block: 'start' });
}

export default function SecurityPage() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const session = useSession();
  const security = useAccountSecurity();

  const revoke = useMutation({
    mutationFn: (sid: string) => api.account.revokeSession(sid),
    onSuccess: (_data, sid) => {
      const current = security.data?.sessions.find((item) => item.id === sid)?.isCurrent;
      if (current) {
        queryClient.setQueryData(['session'], null);
        navigate('/login', { replace: true });
        return;
      }

      message.success('那台设备已经退出。');
      queryClient.invalidateQueries({ queryKey: ['account-security'] });
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '操作没有成功，再试一次。'),
  });

  if (security.isLoading || session.isLoading) {
    return (
      <Page>
        <StateView kind="loading" rows={6} columns={3} />
      </Page>
    );
  }

  if (security.isError || !security.data) {
    return (
      <Page>
        <StateView kind="error" onRetry={() => security.refetch()} />
      </Page>
    );
  }

  const data = security.data;
  const hasMfa = data.mfaMethods.length > 0;
  const current = data.sessions.find((item) => item.isCurrent);
  const displayName = session.data?.displayName ?? session.data?.userName ?? '';
  const passkeyCount = data.passkeys.length;

  return (
    <Page>
      <section className="hero">
        <div>
          <div className="hero-eyebrow">账号安全</div>
          <h1>你好，{displayName}</h1>
          <p>
            {hasMfa ? (
              <>
                你的通行证处于<strong>受保护状态</strong>。
              </>
            ) : (
              '你的通行证还没有第二道验证。'
            )}
          </p>
          <p className="hero-sub">
            {current
              ? `当前设备 · ${current.device ?? '未知设备'} · ${formatDateTime(current.lastSeenAt)}`
              : '没有找到当前设备的记录。'}
          </p>
          <div className="hero-actions">
            <Button type="primary" onClick={() => scrollTo('security-mfa')}>
              {hasMfa ? '管理验证方式' : '开启第二道验证'}
            </Button>
            <Button onClick={() => scrollTo('security-sessions')}>查看登录设备</Button>
          </div>
        </div>

        <div className="hero-facts">
          <div className="hero-fact">
            <span className="k">保护状态</span>
            <span className="v">
              <span className={hasMfa ? 'status-dot' : 'status-dot warn'} />
              {hasMfa ? '已开启' : '未开启'}
            </span>
          </div>
          <div className="hero-fact">
            <span className="k">登录设备</span>
            <span className="v">
              {data.sessions.length}
              <small>台</small>
            </span>
          </div>
          <div className="hero-fact">
            <span className="k">通行密钥</span>
            <span className="v">
              {passkeyCount}
              <small>个</small>
            </span>
          </div>
        </div>
      </section>

      {data.mfaRequired && !hasMfa ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginTop: 24 }}
          message="平台要求每个账号都开启第二道验证。"
          description="绑定验证器或通行密钥，任意一种即可。"
          action={
            <Button size="small" onClick={() => scrollTo('security-mfa')}>
              去绑定
            </Button>
          }
        />
      ) : null}

      <div id="security-mfa" className="stack" style={{ marginTop: 24 }}>
        <TotpCard security={data} />
        <PasskeyCard security={data} />
      </div>

      <div id="security-sessions" style={{ marginTop: 24 }}>
        <Panel title="登录设备" extra={`${data.sessions.length} 台`}>
          <SessionTable
            sessions={data.sessions}
            onRevoke={(sid) => revoke.mutate(sid)}
            revoking={revoke.isPending ? (revoke.variables ?? null) : null}
          />
        </Panel>
      </div>
    </Page>
  );
}
