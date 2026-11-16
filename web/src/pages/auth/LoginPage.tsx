import { useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Alert, App as AntApp, Button, Divider, Form, Input, Typography } from 'antd';
import { api, ApiError } from '../../api';
import type { LoginResponse } from '../../api/types';
import { userHome } from '../../lib/permissions';
import { createPasskey, describePasskeyError, getPasskeyAssertion, isPasskeySupported } from '../../lib/webauthn';
import AuthShell from '../../components/layout/AuthShell';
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
      setErrorText(error instanceof ApiError ? error.message : '没能开始绑定验证器，再试一次。');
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
      if (error instanceof ApiError && (error.status === 403 || error.status === 429)) {
        setErrorText(error.message);
      } else {
        setErrorText('登录名或密码不对，再试一次。');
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
      setErrorText(error instanceof ApiError ? error.message : '验证码不对，看一下验证器再输一次。');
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
      setErrorText(error instanceof ApiError ? error.message : '验证码不对，看一下验证器再输一次。');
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
        : '登录'
      : mode === 'mfa'
        ? '两步验证'
        : '绑定验证器';

  const subtitle =
    mode === 'password'
      ? '用一个账号，进入 MC609 的所有应用。'
      : mode === 'mfa'
        ? '输入验证器里的 6 位数字。'
        : 'MC609 要求多因素认证，先绑定验证器再继续。';

  return (
    <AuthShell
      title={title}
      subtitle={subtitle}
      footer={
        mode === 'password' ? (
          <>
            还没有通行证？<Link to="/register">创建一个</Link>
          </>
        ) : null
      }
    >
      {reauth ? (
        <Alert type="info" showIcon message="请重新验证身份以继续。" style={{ marginBottom: 16 }} />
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
              <Input placeholder="登录名" autoComplete="username" autoFocus />
            </Form.Item>

            <Form.Item
              name="password"
              label="密码"
              rules={[{ required: true, message: '请输入密码。' }]}
            >
              <Input.Password placeholder="密码" autoComplete="current-password" />
            </Form.Item>

            <Button type="primary" htmlType="submit" block size="large" loading={busy}>
              登录
            </Button>
          </Form>

          {isPasskeySupported() ? (
            <>
              <Divider plain style={{ color: 'var(--ink-3)', fontSize: 12 }}>
                或
              </Divider>
              <Button block size="large" onClick={handlePasskeyLogin} loading={busy}>
                使用通行密钥登录
              </Button>
            </>
          ) : null}
        </>
      ) : null}

      {mode === 'mfa' ? (
        <>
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

          <div className="auth-card-foot">
            <Button type="link" onClick={() => setMode('password')} style={{ padding: 0 }}>
              返回重新登录
            </Button>
          </div>
        </>
      ) : null}

      {mode === 'enroll' && enrollment ? (
        <>
          <Alert
            type="warning"
            showIcon
            message="MC609 要求多因素认证，先绑定验证器再继续。"
            description="用手机上的验证器扫描二维码，输入它显示的 6 位数字。"
            style={{ marginBottom: 20 }}
          />

          <div
            style={{
              display: 'flex',
              gap: 20,
              alignItems: 'center',
              flexWrap: 'wrap',
              padding: 16,
              marginBottom: 20,
              border: '1px solid var(--rule)',
              borderRadius: 8,
            }}
          >
            <TotpQrCode value={enrollment.otpAuthUri} size={160} />
            <div style={{ minWidth: 0, flex: 1 }}>
              <div className="text-secondary" style={{ fontSize: 13 }}>
                扫不了码时，手动输入这串密钥
              </div>
              <Typography.Paragraph
                copyable
                className="mono"
                style={{ marginBottom: 0, wordBreak: 'break-all' }}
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
    </AuthShell>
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
