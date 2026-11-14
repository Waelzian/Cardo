import { useNavigate } from 'react-router-dom';
import { App as AntApp, Alert, Card, Space, Spin, Typography } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import { useAccountSecurity } from '../../hooks';
import TotpCard from '../../components/account/TotpCard';
import PasskeyCard from '../../components/account/PasskeyCard';
import SessionTable from '../../components/SessionTable';

export default function SecurityPage() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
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

      message.success('会话已结束。');
      queryClient.invalidateQueries({ queryKey: ['account-security'] });
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '操作失败。'),
  });

  if (security.isLoading) {
    return (
      <div style={{ padding: 48, textAlign: 'center' }}>
        <Spin />
      </div>
    );
  }

  if (!security.data) {
    return <Alert type="error" showIcon message="无法读取账号安全信息。" />;
  }

  return (
    <Space direction="vertical" size={16} style={{ width: '100%', maxWidth: 880 }}>
      <div>
        <Typography.Title level={4} style={{ margin: 0 }}>
          账号安全
        </Typography.Title>
        <Typography.Text type="secondary">
          管理多因素认证与登录设备。修改密码与个人资料将在用户门户中提供。
        </Typography.Text>
      </div>

      {security.data.mfaRequired && security.data.mfaMethods.length === 0 ? (
        <Alert
          type="warning"
          showIcon
          message="平台要求多因素认证，请至少绑定 TOTP 或 Passkey。"
        />
      ) : null}

      <TotpCard security={security.data} />
      <PasskeyCard security={security.data} />

      <Card title="登录设备与会话">
        <SessionTable
          sessions={security.data.sessions}
          onRevoke={(sid) => revoke.mutate(sid)}
          revoking={revoke.isPending ? revoke.variables ?? null : null}
        />
      </Card>
    </Space>
  );
}
