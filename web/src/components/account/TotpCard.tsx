import { useState } from 'react';
import { App as AntApp, Alert, Button, Card, Form, Input, Popconfirm, Space, Tag, Typography } from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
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
    onError: (error) => message.error(error instanceof ApiError ? error.message : '无法开始绑定。'),
  });

  const confirm = useMutation({
    mutationFn: (code: string) => api.account.confirmTotp(code),
    onSuccess: () => {
      message.success('TOTP 已绑定。');
      setEnrollment(null);
      form.resetFields();
      refresh();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '验证码不正确。'),
  });

  const remove = useMutation({
    mutationFn: () => api.account.removeTotp(),
    onSuccess: () => {
      message.success('TOTP 绑定已移除。');
      refresh();
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '移除失败。'),
  });

  return (
    <Card
      title="身份验证器（TOTP）"
      extra={
        bound ? (
          <Tag color="green">已绑定</Tag>
        ) : (
          <Tag>未绑定</Tag>
        )
      }
    >
      {!security.totpEnabled ? (
        <Alert type="warning" showIcon message="平台未启用 TOTP。" />
      ) : bound ? (
        <Space direction="vertical" size={12}>
          <Typography.Text type="secondary">
            登录时除密码外，还需要输入身份验证器中的 6 位验证码。
          </Typography.Text>
          <Popconfirm
            title="移除后登录将不再要求 TOTP。"
            okText="移除"
            cancelText="取消"
            onConfirm={() => remove.mutate()}
          >
            <Button danger loading={remove.isPending}>
              移除 TOTP
            </Button>
          </Popconfirm>
        </Space>
      ) : enrollment ? (
        <Space direction="vertical" size={16} style={{ width: '100%' }}>
          <Space size={20} align="start" wrap>
            <TotpQrCode value={enrollment.otpAuthUri} />
            <Space direction="vertical" size={6} style={{ maxWidth: 320 }}>
              <Typography.Text strong>扫描二维码</Typography.Text>
              <Typography.Text type="secondary">
                使用 Microsoft Authenticator、Google Authenticator 等应用扫描，然后输入显示的 6 位验证码。
              </Typography.Text>
              <Typography.Text type="secondary">无法扫码时手动输入密钥</Typography.Text>
              <Typography.Paragraph
                copyable
                style={{
                  fontFamily: 'ui-monospace, SFMono-Regular, Consolas, monospace',
                  marginBottom: 0,
                  wordBreak: 'break-all',
                }}
              >
                {enrollment.secret}
              </Typography.Paragraph>
            </Space>
          </Space>

          <Form
            form={form}
            layout="inline"
            onFinish={(values) => confirm.mutate(values.code.trim())}
          >
            <Form.Item
              name="code"
              rules={[
                { required: true, message: '请输入验证码。' },
                { len: 6, message: '验证码为 6 位数字。' },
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
            绑定后，登录时需要额外输入验证码，可显著降低密码泄露带来的风险。
          </Typography.Text>
          <Button type="primary" onClick={() => begin.mutate()} loading={begin.isPending}>
            绑定身份验证器
          </Button>
        </Space>
      )}
    </Card>
  );
}
