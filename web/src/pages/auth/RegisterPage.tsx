import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useMutation } from '@tanstack/react-query';
import { Alert, App as AntApp, Button, Card, Form, Input, Result, Typography } from 'antd';
import { api, ApiError } from '../../api';
import type { RegisterRequest } from '../../api/types';
import { usePublicSecurityPolicy, useRegistrationStatus } from '../../hooks';

interface RegisterForm extends RegisterRequest {
  confirm: string;
}

export default function RegisterPage() {
  const navigate = useNavigate();
  const [form] = Form.useForm<RegisterForm>();
  const [errorText, setErrorText] = useState<string | null>(null);
  const status = useRegistrationStatus();
  const policy = usePublicSecurityPolicy();
  const { message } = AntApp.useApp();

  const register = useMutation({ mutationFn: (payload: RegisterRequest) => api.register(payload) });

  async function handleSubmit(values: RegisterForm) {
    setErrorText(null);
    try {
      await register.mutateAsync({
        userName: values.userName,
        email: values.email,
        displayName: values.displayName,
        password: values.password,
      });
    } catch (error) {
      setErrorText(error instanceof ApiError ? error.message : '注册失败，请稍后重试。');
    }
  }

  async function handleResend() {
    const userName = form.getFieldValue('userName');
    if (!userName) {
      message.warning('请先填写登录名。');
      return;
    }

    try {
      const result = await api.resendVerification(String(userName).trim());
      message.success(result.message);
    } catch {
      message.error('发送失败，请稍后重试。');
    }
  }

  const minLength = policy.data?.passwordMinLength ?? 10;

  if (status.data && !status.data.enabled) {
    return (
      <div className="centered-page">
        <Card className="auth-card">
          <Result
            status="info"
            title="未开放自助注册"
            subTitle="请联系管理员获取邀请链接。"
            extra={
              <Button type="primary" onClick={() => navigate('/login')}>
                返回登录
              </Button>
            }
          />
        </Card>
      </div>
    );
  }

  if (register.isSuccess) {
    return (
      <div className="centered-page">
        <Card className="auth-card">
          <Result
            status="success"
            title="验证邮件已发送"
            subTitle="请打开邮件中的链接完成邮箱验证，之后即可登录。"
            extra={
              <>
                <Button type="primary" onClick={() => navigate('/login')}>
                  前往登录
                </Button>
                <Button style={{ marginLeft: 12 }} onClick={handleResend}>
                  重新发送验证邮件
                </Button>
              </>
            }
          />
        </Card>
      </div>
    );
  }

  return (
    <div className="centered-page">
      <Card className="auth-card">
        <div className="brand-title">
          <Typography.Title level={3}>注册账号</Typography.Title>
          <Typography.Text type="secondary">注册后需完成邮箱验证才能登录</Typography.Text>
        </div>

        {errorText ? (
          <Alert type="error" showIcon message={errorText} style={{ marginBottom: 16 }} />
        ) : null}

        {status.data && !status.data.emailDeliveryAvailable ? (
          <Alert
            type="warning"
            showIcon
            message="平台尚未配置邮件服务，暂时无法完成注册。"
            style={{ marginBottom: 16 }}
          />
        ) : null}

        <Form form={form} layout="vertical" onFinish={handleSubmit} requiredMark={false}>
          <Form.Item
            name="userName"
            label="登录名"
            rules={[
              { required: true, message: '请输入登录名。' },
              { min: 3, max: 64, message: '登录名长度需在 3 到 64 个字符之间。' },
            ]}
          >
            <Input placeholder="登录名" autoComplete="username" autoFocus />
          </Form.Item>

          <Form.Item
            name="displayName"
            label="显示名称"
            rules={[{ max: 128, message: '显示名称不能超过 128 个字符。' }]}
          >
            <Input placeholder="显示名称" autoComplete="name" />
          </Form.Item>

          <Form.Item
            name="email"
            label="邮箱"
            rules={[
              { required: true, message: '请输入邮箱。' },
              { type: 'email', message: '邮箱格式不正确。' },
            ]}
          >
            <Input placeholder="you@example.com" autoComplete="email" />
          </Form.Item>

          <Form.Item
            name="password"
            label="密码"
            extra={`至少 ${minLength} 位，需包含字母${policy.data?.passwordRequireDigit ? '和数字' : ''}。`}
            rules={[
              { required: true, message: '请输入密码。' },
              { min: minLength, message: `密码至少需要 ${minLength} 个字符。` },
            ]}
          >
            <Input.Password placeholder="密码" autoComplete="new-password" />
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

          <Button
            type="primary"
            htmlType="submit"
            block
            size="large"
            loading={register.isPending}
            disabled={status.data ? !status.data.emailDeliveryAvailable : false}
          >
            注册
          </Button>
        </Form>

        <div style={{ marginTop: 16, textAlign: 'center' }}>
          <Typography.Link onClick={() => navigate('/login')}>已有账号，前往登录</Typography.Link>
        </div>
      </Card>
    </div>
  );
}
