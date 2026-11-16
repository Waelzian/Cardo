import { useEffect, type ReactNode } from 'react';
import { App as AntApp, Alert, Button, Divider, Form, InputNumber, Select, Space, Switch, Typography } from 'antd';
import { SaveOutlined } from '@ant-design/icons';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { MfaPolicy, SecuritySettings } from '../../api/types';
import { usePlatformInfo, useSecuritySettings } from '../../hooks';
import StateView from '../layout/StateView';

function SectionTitle({ children }: { children: ReactNode }) {
  return (
    <div style={{ marginBottom: 4 }}>
      <Typography.Text strong>{children}</Typography.Text>
    </div>
  );
}

interface FormValues extends SecuritySettings {
  mfaPolicy: MfaPolicy;
}

export default function SecuritySettingsCard() {
  const [form] = Form.useForm<FormValues>();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const settings = useSecuritySettings();
  const info = usePlatformInfo();
  const mfaPolicy = Form.useWatch('mfaPolicy', form);
  const totpEnabled = Form.useWatch('mfaTotpEnabled', form);
  const passkeyEnabled = Form.useWatch('mfaPasskeyEnabled', form);

  useEffect(() => {
    if (settings.data) {
      form.setFieldsValue(settings.data);
    }
  }, [settings.data, form]);

  const save = useMutation({
    mutationFn: (values: FormValues) => api.updateSecuritySettings(values),
    onSuccess: (data) => {
      queryClient.setQueryData(['platform-security'], data);
      message.success('安全策略已保存。');
    },
    onError: (error) => {
      if (error instanceof ApiError && error.fieldErrors) {
        form.setFields(
          Object.entries(error.fieldErrors).map(([name, errors]) => ({
            name: name as keyof FormValues,
            errors,
          })),
        );
        message.error('请检查填写内容。');
        return;
      }

      message.error(error instanceof ApiError ? error.message : '保存失败。');
    },
  });

  const mfaConflict = mfaPolicy === 'required' && !totpEnabled && !passkeyEnabled;

  if (settings.isLoading) {
    return <StateView kind="loading" rows={6} columns={2} />;
  }

  if (settings.isError) {
    return <StateView kind="error" onRetry={() => settings.refetch()} />;
  }

  return (
    <div className="form-wide">
      <Form form={form} layout="vertical" onFinish={(values) => save.mutate(values)}>
        <SectionTitle>注册</SectionTitle>
        <Divider style={{ margin: '12px 0 16px' }} />

        <Form.Item
          name="selfRegistrationEnabled"
          label="允许自助注册"
          valuePropName="checked"
          extra={
            info.data
              ? '开启后用户可自行注册，但必须完成邮箱验证才能登录；未配置邮件服务时无法开启。'
              : undefined
          }
        >
          <Switch />
        </Form.Item>

        <Form.Item name="emailVerificationLifetimeHours" label="邮箱验证链接有效期（小时）">
          <InputNumber min={1} max={168} style={{ width: 200 }} />
        </Form.Item>

        <SectionTitle>密码策略</SectionTitle>
        <Divider style={{ margin: '12px 0 16px' }} />

        <Form.Item
          name="passwordMinLength"
          label="最小长度"
          extra="适用于初始化、邀请激活、注册与管理员建号，范围 10 到 64。"
        >
          <InputNumber min={10} max={64} style={{ width: 200 }} />
        </Form.Item>

        <Space size={32}>
          <Form.Item name="passwordRequireLetter" label="必须包含字母" valuePropName="checked">
            <Switch />
          </Form.Item>
          <Form.Item name="passwordRequireDigit" label="必须包含数字" valuePropName="checked">
            <Switch />
          </Form.Item>
        </Space>

        <Form.Item
          name="passwordRevokeOtherSessions"
          label="修改密码后结束其他设备"
          valuePropName="checked"
        >
          <Switch />
        </Form.Item>

        <SectionTitle>多因素认证</SectionTitle>
        <Divider style={{ margin: '12px 0 16px' }} />

        <Form.Item name="mfaPolicy" label="MFA 策略">
          <Select
            style={{ width: 260 }}
            options={[
              { value: 'disabled', label: '关闭（仅允许用户自行绑定）' },
              { value: 'optional', label: '可选（用户自行决定）' },
              { value: 'required', label: '必须（未绑定则登录后强制绑定）' },
            ]}
          />
        </Form.Item>

        <Space size={32} wrap>
          <Form.Item name="mfaTotpEnabled" label="启用 TOTP" valuePropName="checked">
            <Switch />
          </Form.Item>
          <Form.Item name="mfaPasskeyEnabled" label="启用通行密钥" valuePropName="checked">
            <Switch />
          </Form.Item>
          <Form.Item
            name="mfaPasskeySatisfies"
            label="通行密钥满足多因素认证"
            valuePropName="checked"
            extra="关闭后，即使用通行密钥登录，也仍需再输入一次验证器验证码。"
          >
            <Switch />
          </Form.Item>
        </Space>

        {mfaConflict ? (
          <Alert
            type="warning"
            showIcon
            style={{ marginBottom: 16 }}
            message="要求 MFA 时必须至少启用一种认证方式。"
          />
        ) : null}

        <SectionTitle>登录保护</SectionTitle>
        <Divider style={{ margin: '12px 0 16px' }} />

        <Space size={20} wrap>
          <Form.Item name="lockoutMaxAttempts" label="失败次数阈值">
            <InputNumber min={3} max={100} style={{ width: 140 }} />
          </Form.Item>
          <Form.Item name="lockoutDurationMinutes" label="锁定分钟数">
            <InputNumber min={1} max={1440} style={{ width: 140 }} />
          </Form.Item>
        </Space>

        <SectionTitle>会话与邀请</SectionTitle>
        <Divider style={{ margin: '12px 0 16px' }} />

        <Space size={20} wrap>
          <Form.Item name="sessionLifetimeHours" label="会话有效期（小时）">
            <InputNumber min={1} max={720} style={{ width: 160 }} />
          </Form.Item>
          <Form.Item name="invitationLifetimeHours" label="邀请有效期（小时）">
            <InputNumber min={1} max={720} style={{ width: 160 }} />
          </Form.Item>
        </Space>

        <Divider />

        <Button
          type="primary"
          htmlType="submit"
          icon={<SaveOutlined />}
          loading={save.isPending}
          disabled={mfaConflict}
        >
          保存安全策略
        </Button>
      </Form>
    </div>
  );
}
