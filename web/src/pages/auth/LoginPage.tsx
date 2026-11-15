import { useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Alert, App as AntApp, Button, Card, Divider, Form, Input, Space, Typography } from 'antd';
import { KeyOutlined, LockOutlined, SafetyOutlined, UserOutlined } from '@ant-design/icons';
import { api, ApiError } from '../../api';
import type { LoginResponse } from '../../api/types';
import { userHome } from '../../lib/permissions';
import { createPasskey, describePasskeyError, getPasskeyAssertion, isPasskeySupported } from '../../lib/webauthn';
import TotpQrCode from '../../components/TotpQrCode';

interface LoginForm {
  userName: string;
  password: string;
}

type Mode = 'password' | 'mfa' | 'enroll';

export default function LoginPage() {
  const [form] = Form.useForm<LoginForm>();
  const [codeForm] = Form.useForm<{ code: string }>();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();

  const returnUrl = safeReturnUrl(searchParams.get('returnUrl'));
  const reauth = searchParams.get('reauth') === '1';
  const loginHint = searchParams.get('login_hint')?.trim() || undefined;

  const [mode, setMode] = useState<Mode>('password');
  const [challengeId, setChallengeId] = useState<string | null>(null);
  const [enrollment, setEnrollment] = useState<{ secret: string; otpAuthUri: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const [errorText, setErrorText] = useState<string | null>(null);

  const finish = (response: LoginResponse) => {
    if (response.user) {
      queryClient.setQueryData(['session'], response.user);
    }

    // returnUrl 可能指向服务端端点（如 /connect/authorize），必须整页跳转；
    // navigate() 不会发出请求，会被兜底路由重定向到 /admin，授权请求随之丢失。
    if (returnUrl) {
      window.location.assign(returnUrl);
      return;
    }

    navigate(userHome(response.user), { replace: true });
  };

  const enterMfa = (response: LoginResponse) => {
    if (response.status === 'mfa_required' && response.challengeId) {
      setChallengeId(response.challengeId);
      setMode('mfa');
      return;
    }

    if (response.status === 'mfa_enrollment_required' && response.challengeId) {
      setChallengeId(response.challengeId);
      void beginEnrollment(response.challengeId);
      return;
    }

    finish(response);
  };

  async function beginEnrollment(id: string) {
    setBusy(true);
    setErrorText(null);
    try {
      const result = await api.beginLoginTotpEnrollment(id);
      setEnrollment({ secret: result.secret, otpAuthUri: result.otpAuthUri });
      setMode('enroll');
    } catch (error) {
      setErrorText(error instanceof ApiError ? error.message : '无法开始绑定 TOTP。');
    } finally {
      setBusy(false);
    }
  }

  async function handlePassword(values: LoginForm) {
    setBusy(true);
    setErrorText(null);
    try {
      enterMfa(await api.login(values.userName, values.password));
    } catch (error) {
      if (error instanceof ApiError && error.status === 403) {
        setErrorText(error.message);
      } else if (error instanceof ApiError && error.status === 429) {
        setErrorText(error.message);
      } else {
        setErrorText('登录名或密码不正确。');
      }
    } finally {
      setBusy(false);
    }
  }

  async function handleMfa(values: { code: string }) {
    if (!challengeId) {
      return;
    }

    setBusy(true);
    setErrorText(null);
    try {
      finish(await api.verifyTotp(challengeId, values.code.trim()));
    } catch (error) {
      setErrorText(error instanceof ApiError ? error.message : '验证码校验失败。');
    } finally {
      setBusy(false);
    }
  }

  async function handleEnrollment(values: { code: string }) {
    if (!challengeId) {
      return;
    }

    setBusy(true);
    setErrorText(null);
    try {
      finish(await api.completeLoginTotpEnrollment(challengeId, values.code.trim()));
    } catch (error) {
      setErrorText(error instanceof ApiError ? error.message : '验证码校验失败。');
    } finally {
      setBusy(false);
    }
  }

  async function handlePasskeyLogin() {
    setBusy(true);
    setErrorText(null);
    try {
      const userName = form.getFieldValue('userName') ?? null;
      const begin = await api.passkeyLoginBegin(userName ? String(userName).trim() : null);
      const assertion = await getPasskeyAssertion(begin.options);
      enterMfa(await api.passkeyLoginComplete(begin.ceremonyId, assertion));
    } catch (error) {
      setErrorText(error instanceof ApiError ? error.message : describePasskeyError(error));
    } finally {
      setBusy(false);
    }
  }

  const title =
    mode === 'password'
      ? returnUrl
        ? '登录以继续'
        : '登录管理控制台'
      : mode === 'mfa'
        ? '两步验证'
        : '绑定身份验证器';

  return (
    <div className="centered-page">
      <Card className="auth-card">
        <div className="brand-title">
          <Typography.Title level={3}>{title}</Typography.Title>
          <Typography.Text type="secondary">统一身份认证平台</Typography.Text>
        </div>

        {reauth ? (
          <Alert
            type="info"
            showIcon
            message="请重新验证身份以继续。"
            style={{ marginBottom: 16 }}
          />
        ) : null}

        {errorText ? (
          <Alert
            type="error"
            showIcon
            message={errorText}
            style={{ marginBottom: 16 }}
            closable
            onClose={() => setErrorText(null)}
          />
        ) : null}

        {mode === 'password' ? (
          <>
            <Form
              form={form}
              layout="vertical"
              onFinish={handlePassword}
              requiredMark={false}
              initialValues={{ userName: loginHint }}
            >
              <Form.Item
                name="userName"
                label="登录名"
                rules={[{ required: true, message: '请输入登录名。' }]}
              >
                <Input
                  prefix={<UserOutlined />}
                  placeholder="登录名"
                  autoComplete="username"
                  autoFocus
                />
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

              <Button type="primary" htmlType="submit" block size="large" loading={busy}>
                登录
              </Button>
            </Form>

            {isPasskeySupported() ? (
              <>
                <Divider plain style={{ color: '#8c8c8c', fontSize: 12 }}>
                  或
                </Divider>
                <Button icon={<KeyOutlined />} block size="large" onClick={handlePasskeyLogin} loading={busy}>
                  使用 Passkey 登录
                </Button>
              </>
            ) : null}

            <div style={{ marginTop: 20, textAlign: 'center' }}>
              <Space size={16}>
                <Typography.Link onClick={() => navigate('/register')}>注册账号</Typography.Link>
              </Space>
            </div>
          </>
        ) : null}

        {mode === 'mfa' ? (
          <>
            <Alert
              type="info"
              showIcon
              icon={<SafetyOutlined />}
              message="请输入身份验证器中的 6 位验证码。"
              style={{ marginBottom: 16 }}
            />

            <Form form={codeForm} layout="vertical" onFinish={handleMfa} requiredMark={false}>
              <Form.Item
                name="code"
                label="验证码"
                rules={[
                  { required: true, message: '请输入验证码。' },
                  { len: 6, message: '验证码为 6 位数字。' },
                ]}
              >
                <Input
                  placeholder="123456"
                  inputMode="numeric"
                  maxLength={6}
                  autoComplete="one-time-code"
                  autoFocus
                  style={{ letterSpacing: 6, fontSize: 20, textAlign: 'center' }}
                />
              </Form.Item>

              <Button type="primary" htmlType="submit" block size="large" loading={busy}>
                验证并登录
              </Button>
            </Form>

            <div style={{ marginTop: 12, textAlign: 'center' }}>
              <Typography.Link onClick={() => setMode('password')}>返回重新登录</Typography.Link>
            </div>
          </>
        ) : null}

        {mode === 'enroll' && enrollment ? (
          <>
            <Alert
              type="warning"
              showIcon
              message="平台要求多因素认证，请先绑定身份验证器。"
              description="使用 Microsoft Authenticator、Google Authenticator 等应用扫描二维码，然后输入显示的 6 位验证码。"
              style={{ marginBottom: 16 }}
            />

            <div style={{ display: 'flex', gap: 20, alignItems: 'center', marginBottom: 16 }}>
              <TotpQrCode value={enrollment.otpAuthUri} />
              <div style={{ minWidth: 0 }}>
                <Typography.Text type="secondary">无法扫码时手动输入密钥</Typography.Text>
                <Typography.Paragraph
                  copyable
                  style={{ fontFamily: 'ui-monospace, SFMono-Regular, Consolas, monospace', marginBottom: 0, wordBreak: 'break-all' }}
                >
                  {enrollment.secret}
                </Typography.Paragraph>
              </div>
            </div>

            <Form form={codeForm} layout="vertical" onFinish={handleEnrollment} requiredMark={false}>
              <Form.Item
                name="code"
                label="验证码"
                rules={[
                  { required: true, message: '请输入验证码。' },
                  { len: 6, message: '验证码为 6 位数字。' },
                ]}
              >
                <Input
                  placeholder="123456"
                  inputMode="numeric"
                  maxLength={6}
                  autoComplete="one-time-code"
                  autoFocus
                  style={{ letterSpacing: 6, fontSize: 20, textAlign: 'center' }}
                />
              </Form.Item>

              <Button type="primary" htmlType="submit" block size="large" loading={busy}>
                完成绑定并登录
              </Button>
            </Form>
          </>
        ) : null}
      </Card>
    </div>
  );
}

/** 只允许同源站内路径，避免登录后被重定向到外部站点。 */
function safeReturnUrl(value: string | null) {
  if (!value || !value.startsWith('/') || value.startsWith('//') || value.startsWith('/\\')) {
    return null;
  }

  // 控制字符会被 URL 解析器删除，可能把 "/\t/example.invalid" 变成 "//example.invalid"。
  if (/[\u0000-\u001F\u007F]/.test(value)) {
    return null;
  }

  try {
    const url = new URL(value, window.location.origin);
    if (url.origin !== window.location.origin) {
      return null;
    }

    if (url.pathname.startsWith('//') || url.pathname.startsWith('/\\')) {
      return null;
    }

    return url.pathname + url.search + url.hash;
  } catch {
    return null;
  }
}
