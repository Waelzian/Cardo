import { useState } from 'react';
import { Alert, App as AntApp, Button, Form, Input, Popconfirm, Space, Typography } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import Panel from '../layout/Panel';
import type { AccountSecurity } from '../../api/types';
import TotpQrCode from '../TotpQrCode';

interface Props {
  security: AccountSecurity;
}

export default function TotpCard({ security }: Props) {
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const [form] = Form.useForm<{ code: string }>();
  const [enrollment, setEnrollment] = useState<{ secret: string; otpAuthUri: string } | null>(null);

  const bound = security.mfaMethods.includes('totp');

  const refresh = () => {
    queryClient.invalidateQueries({ queryKey: ['account-security'] });
    queryClient.invalidateQueries({ queryKey: ['session'] });
  };

  const begin = useMutation({
    mutationFn: () => api.account.beginTotp(),
    onSuccess: (data) => setEnrollment(data),
    onError: (error) => message.error(error instanceof ApiError ? error.message : '没能开始绑定，再试一次。'),
  });

  const confirm = useMutation({
    mutationFn: (code: string) => api.account.confirmTotp(code),
    onSuccess: () => {
      message.success('验证器已绑定。');
      setEnrollment(null);
      form.resetFields();
      refresh();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '验证码不对，看一下验证器上的数字再输一次。'),
  });

  const remove = useMutation({
    mutationFn: () => api.account.removeTotp(),
    onSuccess: () => {
      message.success('验证器已移除。');
      refresh();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '移除没有成功，再试一次。'),
  });

  return (
    <Panel
      title="身份验证器"
      extra={
        <span>
          <span className={`status-dot${bound ? '' : ' warn'}`} />
          {bound ? '已绑定' : '未绑定'}
        </span>
      }
    >
      {!security.totpEnabled ? (
        <Alert type="warning" showIcon message="平台没有启用验证器，暂时不能绑定。" />
      ) : bound ? (
        <Space direction="vertical" size={12}>
          <Typography.Text type="secondary">
            每次登录除了密码，还要输入验证器里的 6 位数字。
          </Typography.Text>
          <Popconfirm
            title="移除后，登录不再需要验证器验证码。"
            okText="移除"
            cancelText="取消"
            onConfirm={() => remove.mutate()}
          >
            <Button danger loading={remove.isPending}>
              移除验证器
            </Button>
          </Popconfirm>
        </Space>
      ) : enrollment ? (
        <Space direction="vertical" size={20} style={{ width: '100%' }}>
          <Space size={24} align="start" wrap>
            <TotpQrCode value={enrollment.otpAuthUri} />
            <Space direction="vertical" size={8} style={{ maxWidth: 320 }}>
              <Typography.Text strong>用验证器扫描二维码</Typography.Text>
              <Typography.Text type="secondary">
                微信、Microsoft Authenticator、Google Authenticator 都可以。扫完后输入显示的 6 位数字。
              </Typography.Text>
              <Typography.Text type="secondary">扫不了码时，手动输入这串密钥</Typography.Text>
              <Typography.Paragraph className="mono" copyable style={{ marginBottom: 0, wordBreak: 'break-all' }}>
                {enrollment.secret}
              </Typography.Paragraph>
            </Space>
          </Space>

          <Form form={form} layout="inline" onFinish={(values) => confirm.mutate(values.code.trim())}>
            <Form.Item
              name="code"
              rules={[
                { required: true, message: '请输入验证码。' },
                { len: 6, message: '验证码是 6 位数字。' },
              ]}
            >
              <Input
                placeholder="123456"
                maxLength={6}
                inputMode="numeric"
                style={{ width: 160, letterSpacing: 4 }}
              />
            </Form.Item>
            <Form.Item>
              <Button type="primary" htmlType="submit" loading={confirm.isPending}>
                确认绑定
              </Button>
            </Form.Item>
            <Form.Item>
              <Button onClick={() => setEnrollment(null)}>取消</Button>
            </Form.Item>
          </Form>
        </Space>
      ) : (
        <Space direction="vertical" size={12}>
          <Typography.Text type="secondary">
            绑定后要用手机上的验证器再确认一次。密码泄露时，别人仍然进不来。
          </Typography.Text>
          <Button type="primary" onClick={() => begin.mutate()} loading={begin.isPending}>
            绑定验证器
          </Button>
        </Space>
      )}
    </Panel>
  );
}
