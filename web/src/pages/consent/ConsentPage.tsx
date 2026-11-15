import { useEffect, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import {
  Alert,
  App as AntApp,
  Button,
  Card,
  Divider,
  Result,
  Space,
  Spin,
  Switch,
  Tag,
  Typography,
} from 'antd';
import { CheckCircleFilled, SafetyCertificateOutlined } from '@ant-design/icons';
import { useQuery, useMutation } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import { useSession } from '../../hooks';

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
      <div className="centered-page">
        <Result status="warning" title="缺少授权请求" subTitle="请从应用重新发起登录。" />
      </div>
    );
  }

  if (details.error instanceof ApiError && (details.error.status === 409 || details.error.status === 410)) {
    return (
      <div className="centered-page">
        <Result
          status="info"
          title="授权请求已处理或已过期"
          subTitle="请回到应用重新发起登录。"
          extra={
            <Button type="primary" onClick={() => navigate('/')}>
              返回首页
            </Button>
          }
        />
      </div>
    );
  }

  if (details.error) {
    return (
      <div className="centered-page">
        <Result
          status="warning"
          title="授权请求无效"
          subTitle="请求不存在或已失效，请回到应用重新发起登录。"
          extra={
            <Button type="primary" onClick={() => navigate('/')}>
              返回首页
            </Button>
          }
        />
      </div>
    );
  }

  if (details.isLoading || !details.data || session.isLoading) {
    return (
      <div className="centered-page">
        <Spin size="large" />
      </div>
    );
  }

  const detail = details.data;
  const mainScopes = detail.scopes.filter((scope) => !scope.isOfflineAccess);
  const offlineScope = detail.scopes.find((scope) => scope.isOfflineAccess);

  return (
    <div className="centered-page">
      <Card style={{ width: '100%', maxWidth: 560 }} styles={{ body: { padding: 28 } }}>
        <div className="brand-title">
          <SafetyCertificateOutlined style={{ fontSize: 28, color: '#1f6feb', marginBottom: 8 }} />
          <Typography.Title level={3}>授权 {detail.clientName}</Typography.Title>
          <Typography.Text type="secondary" code>
            {detail.clientId}
          </Typography.Text>
        </div>

        {detail.clientDescription ? (
          <Typography.Paragraph type="secondary" style={{ textAlign: 'center' }}>
            {detail.clientDescription}
          </Typography.Paragraph>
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

        <Typography.Text strong>请求的权限</Typography.Text>
        <Space direction="vertical" size={12} style={{ width: '100%', marginTop: 10 }}>
          {mainScopes.map((scope) => (
            <Space key={scope.name} align="start" size={10}>
              <CheckCircleFilled style={{ color: '#52c41a', marginTop: 4 }} />
              <Space direction="vertical" size={2}>
                <Space size={6}>
                  <Typography.Text strong>{scope.displayName}</Typography.Text>
                  <Typography.Text type="secondary" code style={{ fontSize: 12 }}>
                    {scope.name}
                  </Typography.Text>
                  {scope.alreadyGranted ? <Tag color="green">已授权</Tag> : null}
                </Space>
                {scope.description ? (
                  <Typography.Text type="secondary" style={{ fontSize: 13 }}>
                    {scope.description}
                  </Typography.Text>
                ) : null}
              </Space>
            </Space>
          ))}
        </Space>

        {detail.resourceIdentifier ? (
          <>
            <Divider style={{ margin: '18px 0' }} />
            <Space direction="vertical" size={2}>
              <Typography.Text strong>业务资源</Typography.Text>
              <Typography.Text type="secondary">
                {detail.resourceDisplayName ?? detail.resourceIdentifier}
              </Typography.Text>
              <Typography.Text type="secondary" code style={{ fontSize: 12 }}>
                {detail.resourceIdentifier}
              </Typography.Text>
            </Space>
          </>
        ) : null}

        {offlineScope ? (
          <>
            <Divider style={{ margin: '18px 0' }} />
            <Space align="start" style={{ width: '100%', justifyContent: 'space-between' }}>
              <Space direction="vertical" size={2}>
                <Typography.Text strong>允许离线访问</Typography.Text>
                <Typography.Text type="secondary" style={{ fontSize: 13 }}>
                  应用可以在你不活跃时使用刷新令牌。关闭后，本次授权不会签发 refresh token。
                </Typography.Text>
                {offlineScope.alreadyGranted ? (
                  <Typography.Text type="warning" style={{ fontSize: 13 }}>
                    之前已允许；本次关闭会撤销该同意及现有 refresh token。
                  </Typography.Text>
                ) : null}
              </Space>
              <Switch checked={allowOffline} onChange={setAllowOffline} />
            </Space>
          </>
        ) : null}

        <Divider style={{ margin: '20px 0 14px' }} />

        <Typography.Paragraph type="secondary" style={{ textAlign: 'center', marginBottom: 16 }}>
          以 {session.data?.displayName ?? session.data?.userName} 身份继续
        </Typography.Paragraph>

        <Space style={{ width: '100%', justifyContent: 'flex-end' }}>
          <Button onClick={() => decide.mutate(false)} loading={decide.isPending}>
            拒绝
          </Button>
          <Button type="primary" onClick={() => decide.mutate(true)} loading={decide.isPending}>
            允许
          </Button>
        </Space>
      </Card>
    </div>
  );
}
