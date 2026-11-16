import { useEffect, useState } from 'react';
import type { ChangeEvent } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { Alert, App as AntApp, Button, Form, Input, Switch, Tag } from 'antd';
import { useMutation, useQuery } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import { useSession } from '../../hooks';
import AuthShell from '../../components/layout/AuthShell';
import StateView from '../../components/layout/StateView';

function normalize(value: string) {
  return value.replace(/[^A-Za-z0-9]/g, '').toUpperCase().slice(0, 8);
}

/** 输入时即时清洗并按 XXXX-XXXX 展示，提交前不再需要二次纠偏。 */
function formatUserCode(value: string) {
  const normalized = normalize(value);
  return normalized.length > 4 ? `${normalized.slice(0, 4)}-${normalized.slice(4)}` : normalized;
}

export default function DevicePage() {
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const { message } = AntApp.useApp();
  const session = useSession();
  const [form] = Form.useForm<{ userCode: string }>();
  const [submitted, setSubmitted] = useState<string | null>(() => {
    const initial = normalize(searchParams.get('user_code') ?? '');
    return initial.length === 8 ? initial : null;
  });
  const [allowOffline, setAllowOffline] = useState(false);
  const [decision, setDecision] = useState<'approved' | 'denied' | null>(null);

  const details = useQuery({
    queryKey: ['device', submitted],
    queryFn: () => api.device.get(submitted!),
    enabled: Boolean(submitted),
    retry: false,
  });

  useEffect(() => {
    if (details.data) {
      setAllowOffline(details.data.offlineAccessGranted);
    }
  }, [details.data]);

  useEffect(() => {
    if (details.error instanceof ApiError && details.error.status === 401) {
      const returnUrl = submitted
        ? `/device?user_code=${encodeURIComponent(submitted)}`
        : '/device';
      navigate(`/login?returnUrl=${encodeURIComponent(returnUrl)}`, { replace: true });
    }
  }, [details.error, navigate, submitted]);

  const decide = useMutation({
    mutationFn: (approve: boolean) =>
      api.device.decide({
        userCode: submitted!,
        approve,
        allowOfflineAccess: allowOffline,
      }),
    onSuccess: (result) => setDecision(result.status),
    onError: (error) => message.error(error instanceof ApiError ? error.message : '无法提交设备授权决定。'),
  });

  if (decision) {
    return (
      <AuthShell title="设备激活">
        <StateView
          kind="empty"
          title={decision === 'approved' ? '设备已批准' : '已拒绝设备授权'}
          action={
            <Button type="primary" onClick={() => navigate('/')}>
              返回首页
            </Button>
          }
        />
      </AuthShell>
    );
  }

  if (!submitted) {
    return (
      <AuthShell title="设备激活">
        <Form
          form={form}
          layout="vertical"
          requiredMark={false}
          onFinish={(values) => {
            const normalized = normalize(values.userCode);
            if (normalized.length !== 8) {
              message.error('用户码应为 8 位。');
              return;
            }
            setSubmitted(normalized);
          }}
        >
          <Form.Item
            name="userCode"
            label="用户码"
            rules={[{ required: true, message: '请输入用户码。' }]}
            getValueFromEvent={(event: ChangeEvent<HTMLInputElement>) =>
              formatUserCode(event.target.value)
            }
          >
            <Input
              placeholder="XXXX-XXXX"
              autoFocus
              style={{ letterSpacing: 4, fontSize: 20, textAlign: 'center' }}
            />
          </Form.Item>
          <Button type="primary" htmlType="submit" block size="large">
            继续
          </Button>
        </Form>
      </AuthShell>
    );
  }

  if (details.isLoading || !details.data || session.isLoading) {
    return (
      <AuthShell title="设备激活">
        <StateView kind="loading" rows={4} columns={3} />
      </AuthShell>
    );
  }

  if (details.error) {
    return (
      <AuthShell title="设备激活">
        <StateView
          kind="error"
          title="这组设备码不能用"
          action={
            <>
              <Button
                onClick={() => {
                  setSubmitted(null);
                  setDecision(null);
                }}
              >
                重新输入
              </Button>
              <Button type="primary" onClick={() => navigate('/')}>
                返回首页
              </Button>
            </>
          }
        />
      </AuthShell>
    );
  }

  const detail = details.data;
  const mainScopes = detail.scopes.filter((scope) => !scope.isOfflineAccess);
  const offlineScope = detail.scopes.find((scope) => scope.isOfflineAccess);

  return (
    <AuthShell wide title={`设备激活 · ${detail.clientName}`}>
      {detail.preauthorized ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 16 }}
          message="管理员已预授权该设备"
        />
      ) : null}

      <div className="divider-label">设备申请的权限</div>
      <div className="scope-list">
        {mainScopes.map((scope) => (
          <div className="scope-row" key={scope.name}>
            <span
              className="status-dot"
              aria-hidden="true"
              style={{
                marginTop: 7,
                background: scope.alreadyGranted ? 'var(--ok)' : 'var(--action)',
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
            <div className="scope-desc">不活跃时仍可使用。</div>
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
          批准设备
        </Button>
      </div>
    </AuthShell>
  );
}
