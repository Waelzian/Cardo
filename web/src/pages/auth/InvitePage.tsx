import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { useMutation, useQuery } from '@tanstack/react-query';
import { Alert, Button, Form, Input } from 'antd';
import { api, ApiError } from '../../api';
import { usePublicSecurityPolicy } from '../../hooks';
import AuthShell from '../../components/layout/AuthShell';
import StateView from '../../components/layout/StateView';
import { formatDateTime } from '../../lib/format';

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
      <AuthShell title="激活通行证" subtitle="正在检查邀请链接。">
        <StateView kind="loading" rows={4} columns={3} />
      </AuthShell>
    );
  }

  if (eligibility.isError || !eligibility.data) {
    return (
      <AuthShell title="激活通行证">
        <StateView
          kind="error"
          title="邀请链接无效"
          description="这条链接已经用过或过期了。让管理员再发一条。"
          action={
            <Button type="primary" onClick={() => navigate('/login')}>
              前往登录
            </Button>
          }
        />
      </AuthShell>
    );
  }

  if (accept.isSuccess) {
    return (
      <AuthShell title="激活通行证">
        <StateView
          kind="empty"
          title="这张通行证已经激活"
          description={`登录名 ${accept.data.userName} 现在可以用了。`}
          action={
            <Button type="primary" onClick={() => navigate('/login')}>
              前往登录
            </Button>
          }
        />
      </AuthShell>
    );
  }

  const minLength = policy.data?.passwordMinLength ?? 10;

  return (
    <AuthShell
      title="激活通行证"
      subtitle={`${eligibility.data.displayName}（${eligibility.data.userName}）`}
      footer={`邀请链接有效期至 ${formatDateTime(eligibility.data.expiresAt)}`}
    >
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
    </AuthShell>
  );
}
