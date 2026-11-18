import { useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  Alert,
  App as AntApp,
  Button,
  Input,
  Modal,
  Radio,
  Space,
  Typography,
} from 'antd';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import { setStepUpHandler, type StepUpRequirement } from '../../api/http';
import { describePasskeyError, getPasskeyAssertion, isPasskeySupported } from '../../lib/webauthn';

type Method = 'pwd' | 'otp' | 'fido';

/**
 * 敏感操作的全局再认证拦截器。页面发起的请求收到 403 reauth_required /
 * mfa_enrollment_required 时，http 客户端会等待这里完成验证后自动重试原请求。
 */
export default function StepUpGate() {
  const [requirement, setRequirement] = useState<StepUpRequirement | null>(null);
  const [method, setMethod] = useState<Method>('pwd');
  const [password, setPassword] = useState('');
  const [code, setCode] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const resolverRef = useRef<((verified: boolean) => void) | null>(null);
  const sharedRef = useRef<Promise<boolean> | null>(null);
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();

  const methods = useQuery({
    queryKey: ['step-up-methods'],
    queryFn: api.account.stepUpMethods,
    enabled: requirement !== null && requirement.error !== 'mfa_enrollment_required',
    retry: false,
    staleTime: 0,
  });

  useEffect(() => {
    setStepUpHandler((next) => {
      if (sharedRef.current) {
        return sharedRef.current;
      }

      setRequirement(next);
      setError(null);
      setPassword('');
      setCode('');

      const pending = new Promise<boolean>((resolve) => {
        resolverRef.current = resolve;
      });
      sharedRef.current = pending;
      return pending;
    });

    return () => setStepUpHandler(null);
  }, []);

  useEffect(() => {
    const data = methods.data;
    if (!data || !requirement) {
      return;
    }

    // mfa 级只接受 otp / fido；reauth 级只接受 pwd / fido。
    const candidates: Method[] = requirement.required === 'mfa' ? ['otp', 'fido'] : ['pwd', 'fido'];
    const available = candidates.filter((candidate) =>
      candidate === 'pwd' ? data.password : candidate === 'otp' ? data.totp : data.passkey,
    );

    if (available.length > 0) {
      setMethod(available[0]);
    }
  }, [methods.data, requirement]);

  function close(verified: boolean) {
    resolverRef.current?.(verified);
    resolverRef.current = null;
    sharedRef.current = null;
    setRequirement(null);
    setError(null);
    setPassword('');
    setCode('');
  }

  async function verifyWithPasskey() {
    const begin = await api.account.beginStepUpPasskey();
    const assertion = await getPasskeyAssertion(begin.options);
    await api.account.stepUp({
      method: 'fido',
      ceremonyId: begin.ceremonyId,
      assertion,
    });
  }

  async function verify() {
    if (!requirement) {
      return;
    }

    setBusy(true);
    setError(null);

    try {
      if (method === 'pwd' && !allowPassword) {
        setError('该操作需要验证器或通行密钥。');
        return;
      }

      if (method === 'otp' && !allowTotp) {
        setError('该操作不能用验证器单独完成，请使用密码或通行密钥。');
        return;
      }

      if (method === 'pwd') {
        if (!password) {
          setError('请输入当前密码。');
          return;
        }

        await api.account.stepUp({ method: 'pwd', password });
      } else if (method === 'otp') {
        if (!code.trim()) {
          setError('请输入验证码。');
          return;
        }

        await api.account.stepUp({ method: 'otp', code: code.trim() });
      } else {
        await verifyWithPasskey();
      }

      queryClient.invalidateQueries({ queryKey: ['session'] });
      message.success('验证通过。');
      close(true);
    } catch (caught) {
      if (method === 'fido') {
        setError(describePasskeyError(caught));
      } else {
        setError(caught instanceof ApiError ? caught.message : '验证失败，请重试。');
      }
    } finally {
      setBusy(false);
    }
  }

  const enrollmentRequired = requirement?.error === 'mfa_enrollment_required';
  const allowPassword = requirement?.required !== 'mfa';
  const allowTotp = requirement?.required === 'mfa';
  const methodOptions = [
    allowPassword && methods.data?.password ? { value: 'pwd', label: '密码' } : null,
    allowTotp && methods.data?.totp ? { value: 'otp', label: '验证器' } : null,
    methods.data?.passkey ? { value: 'fido', label: '通行密钥' } : null,
  ].filter((item): item is { value: Method; label: string } => item !== null);

  return (
    <Modal
      open={requirement !== null}
      title={requirement?.required === 'mfa' ? '需要多因素验证' : '需要重新验证'}
      onCancel={() => close(false)}
      destroyOnHidden
      maskClosable={false}
      footer={null}
    >
      {enrollmentRequired ? (
        <Space direction="vertical" size={16} style={{ width: '100%' }}>
          <Alert
            type="warning"
            showIcon
            message="该操作需要多因素认证，但账号尚未绑定验证器或通行密钥。"
          />
          <Button
            type="primary"
            onClick={() => {
              close(false);
              navigate('/account/security');
            }}
          >
            去绑定
          </Button>
        </Space>
      ) : (
        <Space direction="vertical" size={16} style={{ width: '100%' }}>
          <Typography.Text type="secondary">
            验证结果在 {Math.max(1, Math.round((requirement?.windowSeconds ?? 900) / 60))} 分钟内有效。
          </Typography.Text>

          {methods.isLoading ? (
            <Typography.Text type="secondary">正在读取可用的验证方式…</Typography.Text>
          ) : methods.isError ? (
            <Alert type="error" showIcon message="没能读取可用的验证方式。" />
          ) : methodOptions.length === 0 ? (
            <Alert
              type="warning"
              showIcon
              message="账号没有可用的验证方式，请先在账号安全页绑定验证器或通行密钥。"
            />
          ) : (
            <Radio.Group
              value={method}
              onChange={(event) => {
                setMethod(event.target.value as Method);
                setError(null);
              }}
              options={methodOptions}
              optionType="button"
            />
          )}

          {method === 'pwd' ? (
            <Input.Password
              autoFocus
              placeholder="当前密码"
              value={password}
              onChange={(event) => setPassword(event.target.value)}
              onPressEnter={() => void verify()}
            />
          ) : method === 'otp' ? (
            <Input
              autoFocus
              inputMode="numeric"
              maxLength={8}
              placeholder="验证器验证码"
              value={code}
              onChange={(event) => setCode(event.target.value)}
              onPressEnter={() => void verify()}
            />
          ) : (
            <Typography.Text type="secondary">
              使用当前设备上已绑定的通行密钥完成验证。
            </Typography.Text>
          )}

          {error ? <Alert type="error" showIcon message={error} /> : null}

          <Space>
            <Button onClick={() => close(false)}>取消</Button>
            <Button
              type="primary"
              loading={busy}
              disabled={
                enrollmentRequired ||
                methods.isLoading ||
                methodOptions.length === 0 ||
                (method === 'fido' && !isPasskeySupported())
              }
              onClick={() => void verify()}
            >
              {method === 'fido' ? '使用通行密钥验证' : '验证'}
            </Button>
          </Space>
        </Space>
      )}
    </Modal>
  );
}
