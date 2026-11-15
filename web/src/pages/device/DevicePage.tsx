import { useEffect, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import {
  Alert,
  App as AntApp,
  Button,
  Card,
  Divider,
  Form,
  Input,
  Result,
  Space,
  Spin,
  Switch,
  Tag,
  Typography,
} from 'antd';
import { CheckCircleFilled, SafetyCertificateOutlined } from '@ant-design/icons';
import { useMutation, useQuery } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import { useSession } from '../../hooks';

function normalize(value: string) {
  return value.replace(/[^A-Za-z0-9]/g, '').toUpperCase().slice(0, 8);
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
      <div className="centered-page">
        <Result
          status={decision === 'approved' ? 'success' : 'info'}
          title={decision === 'approved' ? '设备已批准' : '已拒绝设备授权'}
          subTitle={
            decision === 'approved'
              ? '请回到设备继续，令牌会在设备下一次轮询时签发。'
              : '设备不会获得令牌。'
          }
          extra={
            <Button type="primary" onClick={() => navigate('/')}>
              返回首页
            </Button>
          }
        />
      </div>
    );
  }

  if (!submitted) {
    return (
      <div className="centered-page">
        <Card style={{ width: '100%', maxWidth: 440 }}>
          <div className="brand-title">
            <SafetyCertificateOutlined style={{ fontSize: 28, color: '#1f6feb', marginBottom: 8 }} />
            <Typography.Title level={3}>设备激活</Typography.Title>
            <Typography.Text type="secondary">输入设备屏幕上显示的用户码。</Typography.Text>
          </div>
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
        </Card>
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

  if (details.error) {
    return (
      <div className="centered-page">
        <Result
          status="warning"
          title="设备码无效或已过期"
          subTitle="请确认设备上显示的用户码，或重新发起设备授权。"
          extra={
            <Space>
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
            </Space>
          }
        />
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
          <Typography.Title level={3}>设备激活 · {detail.clientName}</Typography.Title>
          <Typography.Text type="secondary" code>
            {detail.clientId}
          </Typography.Text>
        </div>

        {detail.preauthorized ? (
          <Alert
            type="info"
            showIcon
            style={{ marginBottom: 16 }}
            message="管理员已预授权该设备"
            description="设备授权仍需你在这里明确确认。"
          />
        ) : null}

        <Typography.Text strong>设备申请的权限</Typography.Text>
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

        {offlineScope ? (
          <>
            <Divider style={{ margin: '18px 0' }} />
            <Space align="start" style={{ width: '100%', justifyContent: 'space-between' }}>
              <Space direction="vertical" size={2}>
                <Typography.Text strong>允许离线访问</Typography.Text>
                <Typography.Text type="secondary" style={{ fontSize: 13 }}>
                  设备可以在你不活跃时使用刷新令牌。
                </Typography.Text>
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
            批准设备
          </Button>
        </Space>
      </Card>
    </div>
  );
}
