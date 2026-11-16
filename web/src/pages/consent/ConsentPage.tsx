import { useEffect, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { Alert, App as AntApp, Button, Switch, Tag } from 'antd';
import { useQuery, useMutation } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import { useSession } from '../../hooks';
import AuthShell from '../../components/layout/AuthShell';
import StateView from '../../components/layout/StateView';

export default function ConsentPage() {
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const { message } = AntApp.useApp();
  const session = useSession();
  const requestId = searchParams.get('request_id');
  const [allowOffline, setAllowOffline] = useState(false);

  const details = useQuery({
    queryKey: ['consent', requestId],
    queryFn: () => api.consent.get(requestId!),
    enabled: Boolean(requestId),
    retry: false,
  });

  useEffect(() => {
    if (details.data) {
      setAllowOffline(details.data.offlineAccessGranted);
    }
  }, [details.data]);

  useEffect(() => {
    if (details.error instanceof ApiError && details.error.status === 401) {
      const returnUrl = `${window.location.pathname}${window.location.search}`;
      navigate(`/login?returnUrl=${encodeURIComponent(returnUrl)}`, { replace: true });
    }
  }, [details.error, navigate]);

  const decide = useMutation({
    mutationFn: (approve: boolean) =>
      api.consent.decide(requestId!, { approve, allowOfflineAccess: allowOffline }),
    onSuccess: (result) => {
      window.location.assign(result.redirectUrl);
    },
    onError: (error) => {
      message.error(error instanceof ApiError ? error.message : '无法提交授权决定。');
    },
  });

  if (!requestId) {
    return (
      <AuthShell title="授权请求">
        <StateView
          kind="error"
          title="缺少授权请求"
          description="从应用里重新点一次登录。"
          action={<Button type="primary" onClick={() => navigate('/')}>返回首页</Button>}
        />
      </AuthShell>
    );
  }

  if (details.error instanceof ApiError && (details.error.status === 409 || details.error.status === 410)) {
    return (
      <AuthShell title="授权请求">
        <StateView
          kind="empty"
          title="这次授权已经处理过"
          description="回到应用重新点一次登录。"
          action={<Button type="primary" onClick={() => navigate('/')}>返回首页</Button>}
        />
      </AuthShell>
    );
  }

  if (details.error) {
    return (
      <AuthShell title="授权请求">
        <StateView
          kind="error"
          title="授权请求无效"
          description="这次请求已经失效。回到应用重新点一次登录。"
          action={<Button type="primary" onClick={() => navigate('/')}>返回首页</Button>}
        />
      </AuthShell>
    );
  }

  if (details.isLoading || !details.data || session.isLoading) {
    return (
      <AuthShell title="授权请求" subtitle="正在读取应用申请的权限。">
        <StateView kind="loading" rows={4} columns={3} />
      </AuthShell>
    );
  }

  const detail = details.data;
  const mainScopes = detail.scopes.filter((scope) => !scope.isOfflineAccess);
  const offlineScope = detail.scopes.find((scope) => scope.isOfflineAccess);

  return (
    <AuthShell wide title={`授权 ${detail.clientName}`} subtitle={detail.clientId}>
      {detail.clientDescription ? (
        <p className="text-secondary" style={{ marginTop: -8, marginBottom: 18, fontSize: 13 }}>
          {detail.clientDescription}
        </p>
      ) : null}

      {detail.preauthorized ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 16 }}
          message="管理员已预授权以下权限"
          description="你仍可以拒绝本次请求；拒绝不会修改管理员配置。"
        />
      ) : null}

      <div className="divider-label">请求的权限</div>
      <div className="scope-list">
        {mainScopes.map((scope) => (
          <div className="scope-row" key={scope.name}>
            <span
              className="status-dot"
              aria-hidden="true"
              style={{
                marginTop: 7,
                background: scope.alreadyGranted ? 'var(--ok)' : 'var(--line-1)',
              }}
            />
            <div style={{ minWidth: 0 }}>
              <div className="scope-title">
                {scope.displayName}
                {scope.alreadyGranted ? (
                  <Tag color="green" style={{ marginInlineEnd: 0 }}>
                    已授权
                  </Tag>
                ) : null}
              </div>
              {scope.description ? <div className="scope-desc">{scope.description}</div> : null}
              <div className="scope-code">{scope.name}</div>
            </div>
          </div>
        ))}
      </div>

      {detail.resourceIdentifier ? (
        <div style={{ padding: '16px 0', borderBottom: '1px solid var(--rule)' }}>
          <div className="scope-title">业务资源</div>
          <div className="scope-desc">{detail.resourceDisplayName ?? detail.resourceIdentifier}</div>
          <div className="scope-code">{detail.resourceIdentifier}</div>
        </div>
      ) : null}

      {offlineScope ? (
        <div
          style={{
            display: 'flex',
            alignItems: 'flex-start',
            justifyContent: 'space-between',
            gap: 16,
            padding: '16px 0',
            borderBottom: '1px solid var(--rule)',
          }}
        >
          <div style={{ minWidth: 0 }}>
            <div className="scope-title">允许离线访问</div>
            <div className="scope-desc">
              应用可以在你不活跃时继续代表你访问。关闭后，这次授权不会签发长期凭证。
            </div>
            {offlineScope.alreadyGranted ? (
              <div className="scope-desc" style={{ color: 'var(--warn)' }}>
                之前已经允许过；关闭会一并撤销旧的长期凭证。
              </div>
            ) : null}
          </div>
          <Switch checked={allowOffline} onChange={setAllowOffline} />
        </div>
      ) : null}

      <div className="auth-identity">
        以 {session.data?.displayName ?? session.data?.userName} 身份继续
      </div>

      <div className="auth-actions">
        <Button onClick={() => decide.mutate(false)} loading={decide.isPending}>
          拒绝
        </Button>
        <Button type="primary" onClick={() => decide.mutate(true)} loading={decide.isPending}>
          允许
        </Button>
      </div>
    </AuthShell>
  );
}
