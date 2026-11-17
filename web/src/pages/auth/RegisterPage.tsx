import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { useMutation } from '@tanstack/react-query';
import { Alert, App as AntApp, Button, Form, Input } from 'antd';
import { api, ApiError } from '../../api';
import type { RegisterRequest } from '../../api/types';
import { usePublicSecurityPolicy, useRegistrationStatus } from '../../hooks';
import AuthShell from '../../components/layout/AuthShell';
import StateView from '../../components/layout/StateView';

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

  const [resendCooldown, setResendCooldown] = useState(0);
  const resend = useMutation({
    mutationFn: (userName: string) => api.resendVerification(userName),
    onSuccess: (result) => {
      message.success(result.message);
      setResendCooldown(60);
    },
    onError: () => message.error('发送失败，请稍后重试。'),
  });

  useEffect(() => {
    if (resendCooldown <= 0) {
      return;
    }

    const timer = setTimeout(() => setResendCooldown((value) => value - 1), 1000);
    return () => clearTimeout(timer);
  }, [resendCooldown]);

  const requestResend = () => {
    const userName = form.getFieldValue('userName');
    if (!userName) {
      message.warning('请先填写登录名。');
      return;
    }

    resend.mutate(String(userName).trim());
  };

  const minLength = policy.data?.passwordMinLength ?? 10;

  if (status.isLoading) {
    return (
      <AuthShell title="创建通行证">
        <StateView kind="loading" variant="auth" />
      </AuthShell>
    );
  }

  if (status.data && !status.data.enabled) {
    return (
      <AuthShell title="创建通行证">
        <StateView
          kind="empty"
          title="未开放自助注册"
          action={
            <Button type="primary" onClick={() => navigate('/login')}>
              返回登录
            </Button>
          }
        />
      </AuthShell>
    );
  }

  if (register.isSuccess) {
    return (
      <AuthShell title="创建通行证">
        <StateView
          kind="empty"
          title="邮件已发出"
          action={
            <>
              <Button type="primary" onClick={() => navigate('/login')}>
                前往登录
              </Button>
              <Button
                onClick={requestResend}
                loading={resend.isPending}
                disabled={resendCooldown > 0}
              >
                {resendCooldown > 0 ? `${resendCooldown} 秒后可重发` : '重新发送验证邮件'}
              </Button>
            </>
          }
        />
      </AuthShell>
    );
  }

  return (
    <AuthShell
      title="创建通行证"
      footer={
        <>
          <Link to="/login">登录</Link>
        </>
      }
    >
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
          <Input placeholder="登录名" autoComplete="username" autoFocus maxLength={64} />
        </Form.Item>

        <Form.Item
          name="displayName"
          label="显示名称"
          rules={[{ max: 128, message: '显示名称不能超过 128 个字符。' }]}
        >
          <Input placeholder="显示名称" autoComplete="name" maxLength={128} />
        </Form.Item>

        <Form.Item
          name="email"
          label="邮箱"
          rules={[
            { required: true, message: '请输入邮箱。' },
            { type: 'email', message: '邮箱格式不正确。' },
          ]}
        >
          <Input placeholder="you@example.com" autoComplete="email" maxLength={256} />
        </Form.Item>

        <Form.Item
          name="password"
          label="密码"
          rules={[
            { required: true, message: '请输入密码。' },
            { min: minLength, message: `密码至少需要 ${minLength} 个字符。` },
          ]}
        >
          <Input.Password placeholder="密码" autoComplete="new-password" maxLength={128} />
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
          <Input.Password placeholder="再次输入密码" autoComplete="new-password" maxLength={128} />
        </Form.Item>

        <Button
          type="primary"
          htmlType="submit"
          block
          loading={register.isPending}
          disabled={status.data ? !status.data.emailDeliveryAvailable : false}
        >
          注册
        </Button>
      </Form>
    </AuthShell>
  );
}
