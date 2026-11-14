import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { useMutation, useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Form, Input, Result, Space, Spin, Typography } from 'antd';
import { api, ApiError } from '../../api';
import { usePublicSecurityPolicy } from '../../hooks';

interface AcceptForm {
  password: string;
  confirm: string;
}

export default function InvitePage() {
  const { token = '' } = useParams();
  const navigate = useNavigate();
  const [form] = Form.useForm<AcceptForm>();
  const [errorText, setErrorText] = useState<string | null>(null);
  const eligibility = useQuery({
    queryKey: ['invitation', token],
    queryFn: () => api.invitationPreview(token),
    retry: false,
  });
  const policy = usePublicSecurityPolicy();

  const accept = useMutation({
    mutationFn: (values: AcceptForm) => api.acceptInvitation(token, values.password),
  });

  async function handleSubmit(values: AcceptForm) {
    setErrorText(null);
    try {
      await accept.mutateAsync(values);
    } catch (error) {
      setErrorText(error instanceof ApiError ? error.message : '激活失败，请稍后重试。');
    }
  }

  if (eligibility.isLoading) {
    return (
      <div className="centered-page">
        <Spin size="large" />
      </div>
    );
  }

  if (eligibility.isError || !eligibility.data) {
    return (
      <div className="centered-page">
        <Card className="auth-card">
          <Result
            status="warning"
            title="邀请链接无效"
            subTitle="链接可能已过期、已被使用，或账号已激活。请联系管理员重新发送邀请。"
            extra={
              <Button type="primary" onClick={() => navigate('/login')}>
                前往登录
              </Button>
            }
          />
        </Card>
      </div>
    );
  }

  if (accept.isSuccess) {
    return (
      <div className="centered-page">
        <Card className="auth-card">
          <Result
            status="success"
            title="账号已激活"
            subTitle={`登录名 ${accept.data.userName} 可以登录了。`}
            extra={
              <Button type="primary" onClick={() => navigate('/login')}>
                前往登录
              </Button>
            }
          />
        </Card>
      </div>
    );
  }

  const minLength = policy.data?.passwordMinLength ?? 10;

  return (
    <div className="centered-page">
      <Card className="auth-card">
        <div className="brand-title">
          <Typography.Title level={3}>激活账号</Typography.Title>
          <Typography.Text type="secondary">
            {eligibility.data.displayName}（{eligibility.data.userName}）
          </Typography.Text>
        </div>

        {errorText ? (
          <Alert type="error" showIcon message={errorText} style={{ marginBottom: 16 }} />
        ) : null}

        <Form form={form} layout="vertical" onFinish={handleSubmit} requiredMark={false}>
          <Form.Item
            name="password"
            label="设置密码"
            extra={`至少 ${minLength} 位，需包含字母${policy.data?.passwordRequireDigit ? '和数字' : ''}。`}
            rules={[
              { required: true, message: '请输入密码。' },
              { min: minLength, message: `密码至少需要 ${minLength} 个字符。` },
            ]}
          >
            <Input.Password placeholder="新密码" autoComplete="new-password" autoFocus />
          </Form.Item>

          <Form.Item
            name="confirm"
            label="确认密码"
            dependencies={['password']}
            rules={[
              { required: true, message: '请再次输入密码。' },
              ({ getFieldValue }) => ({
                validator(_, value) {
                  return !value || getFieldValue('password') === value
                    ? Promise.resolve()
                    : Promise.reject(new Error('两次输入的密码不一致。'));
                },
              }),
            ]}
          >
            <Input.Password placeholder="再次输入密码" autoComplete="new-password" />
          </Form.Item>

          <Button type="primary" htmlType="submit" block size="large" loading={accept.isPending}>
            设置密码并激活
          </Button>
        </Form>

        <div style={{ marginTop: 16, textAlign: 'center' }}>
          <Space>
            <Typography.Text type="secondary">链接有效期至</Typography.Text>
            <Typography.Text>
              {new Date(eligibility.data.expiresAt).toLocaleString('zh-CN', { hour12: false })}
            </Typography.Text>
          </Space>
        </div>
      </Card>
    </div>
  );
}
