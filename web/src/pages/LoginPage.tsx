import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { App as AntApp, Button, Card, Form, Input, Typography } from 'antd';
import { LockOutlined, UserOutlined } from '@ant-design/icons';
import { api, ApiError } from '../api/client';
import type { SessionUser } from '../api/types';

interface LoginForm {
  userName: string;
  password: string;
}

export default function LoginPage() {
  const [form] = Form.useForm<LoginForm>();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const [submitting, setSubmitting] = useState(false);

  const login = useMutation({
    mutationFn: (values: LoginForm) => api.login(values.userName, values.password),
    onSuccess: (user: SessionUser) => {
      queryClient.setQueryData(['session'], user);
      navigate('/admin', { replace: true });
    },
    onError: (error: unknown) => {
      if (error instanceof ApiError && error.code === 'account_disabled') {
        message.error(error.message);
        return;
      }

      message.error('登录名或密码不正确。');
    },
  });

  async function handleSubmit(values: LoginForm) {
    setSubmitting(true);
    try {
      await login.mutateAsync(values);
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <div className="centered-page">
      <Card className="auth-card">
        <div className="brand-title">
          <Typography.Title level={3}>登录管理控制台</Typography.Title>
          <Typography.Text type="secondary">统一身份认证平台</Typography.Text>
        </div>

        <Form form={form} layout="vertical" onFinish={handleSubmit} requiredMark={false}>
          <Form.Item
            name="userName"
            label="登录名"
            rules={[{ required: true, message: '请输入登录名。' }]}
          >
            <Input prefix={<UserOutlined />} placeholder="登录名" autoComplete="username" autoFocus />
          </Form.Item>

          <Form.Item
            name="password"
            label="密码"
            rules={[{ required: true, message: '请输入密码。' }]}
          >
            <Input.Password
              prefix={<LockOutlined />}
              placeholder="密码"
              autoComplete="current-password"
            />
          </Form.Item>

          <Button type="primary" htmlType="submit" block size="large" loading={submitting}>
            登录
          </Button>
        </Form>
      </Card>
    </div>
  );
}
