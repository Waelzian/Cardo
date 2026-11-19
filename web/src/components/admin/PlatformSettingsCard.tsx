import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  App as AntApp,
  Button,
  Divider,
  Form,
  Input,
  InputNumber,
  Space,
  Switch,
  Typography,
} from 'antd';
import { SaveOutlined, SendOutlined } from '@ant-design/icons';
import { api, ApiError } from '../../api';
import { useSession } from '../../hooks';
import { hasPermission } from '../../lib/permissions';
import StateView from '../layout/StateView';
import PermissionGate from '../PermissionGate';

interface SettingsForm {
  platformName: string;
  publicBaseUrl: string;
  smtpEnabled: boolean;
  smtpHost: string;
  smtpPort: number;
  smtpUser: string;
  smtpPassword: string;
  smtpFrom: string;
  smtpUseStartTls: boolean;
}

export default function PlatformSettingsCard() {
  const [form] = Form.useForm<SettingsForm>();
  const queryClient = useQueryClient();
  const { message } = AntApp.useApp();
  const settings = useQuery({ queryKey: ['platform-settings'], queryFn: api.platformSettings });
  const session = useSession();
  const readOnly = !hasPermission(session.data, 'platform.settings.write');
  const smtpEnabled = Form.useWatch('smtpEnabled', form);

  const [saving, setSaving] = useState(false);
  const [testTo, setTestTo] = useState('');
  const [testing, setTesting] = useState(false);

  useEffect(() => {
    if (!settings.data) {
      return;
    }

    form.setFieldsValue({
      platformName: settings.data.platformName,
      publicBaseUrl: settings.data.publicBaseUrl ?? '',
      smtpEnabled: settings.data.smtp.enabled,
      smtpHost: settings.data.smtp.host ?? '',
      smtpPort: settings.data.smtp.port,
      smtpUser: settings.data.smtp.user ?? '',
      smtpPassword: '',
      smtpFrom: settings.data.smtp.from ?? '',
      smtpUseStartTls: settings.data.smtp.useStartTls,
    });
  }, [settings.data, form]);

  async function handleSave(values: SettingsForm) {
    setSaving(true);

    try {
      const updated = await api.updateSettings({
        platformName: values.platformName.trim(),
        publicBaseUrl: values.publicBaseUrl.trim().replace(/\/+$/, ''),
        smtp: values.smtpEnabled
          ? {
              enabled: true,
              host: values.smtpHost,
              port: values.smtpPort,
              user: values.smtpUser || null,
              password: values.smtpPassword || null,
              from: values.smtpFrom,
              useStartTls: values.smtpUseStartTls,
            }
          : null,
      });

      queryClient.setQueryData(['platform-settings'], updated);
      await queryClient.invalidateQueries({ queryKey: ['platform-info'] });
      form.setFieldValue('smtpPassword', '');
      message.success('设置已保存。');
    } catch (error) {
      if (error instanceof ApiError && error.fieldErrors) {
        form.setFields(
          Object.entries(error.fieldErrors).map(([name, errors]) => ({
            name: (name === 'smtp.host' ? 'smtpHost' : name) as keyof SettingsForm,
            errors,
          })),
        );
        message.error('请检查填写内容。');
      } else {
        message.error(error instanceof Error ? error.message : '保存失败。');
      }
    } finally {
      setSaving(false);
    }
  }

  async function handleTestEmail() {
    if (!testTo.trim()) {
      message.warning('请填写收件地址。');
      return;
    }

    setTesting(true);

    try {
      const result = await api.testEmail(testTo.trim());
      if (result.success) {
        message.success('测试邮件已发送。');
      } else {
        message.error(result.error ?? '发送失败。');
      }
    } catch (error) {
      message.error(error instanceof Error ? error.message : '发送失败。');
    } finally {
      setTesting(false);
    }
  }

  if (settings.isLoading) {
    return <StateView kind="loading" variant="form" />;
  }

  if (settings.isError) {
    return <StateView kind="error" onRetry={() => settings.refetch()} />;
  }

  return (
    <div className="form-wide">
      <Form form={form} layout="vertical" disabled={readOnly} onFinish={handleSave}>
        <Typography.Text type="secondary">基本信息</Typography.Text>
        <Divider style={{ margin: '12px 0 16px' }} />

        <Form.Item
          name="platformName"
          label="平台名称"
          rules={[{ required: true, message: '请填写平台名称。' }]}
        >
          <Input placeholder="用于登录页、门户和邮件中显示" maxLength={64} />
        </Form.Item>

        <Form.Item
          name="publicBaseUrl"
          label="访问地址"
          rules={[{ required: true, message: '请填写访问地址。' }]}
        >
          <Input placeholder="https://sso.example.com" />
        </Form.Item>

        <Typography.Text type="secondary">邮件服务</Typography.Text>
        <Divider style={{ margin: '12px 0 16px' }} />

        <Form.Item name="smtpEnabled" label="启用邮件服务" valuePropName="checked">
          <Switch />
        </Form.Item>

        {smtpEnabled && (
          <>
            <Form.Item
              name="smtpHost"
              label="SMTP 服务器"
              rules={[{ required: true, message: '请填写 SMTP 服务器地址。' }]}
            >
              <Input placeholder="smtp.example.com" />
            </Form.Item>

            <Space size={16} style={{ display: 'flex' }}>
              <Form.Item
                name="smtpPort"
                label="端口"
                rules={[{ required: true, message: '请填写端口。' }]}
                style={{ flex: 1 }}
              >
                <InputNumber min={1} max={65535} style={{ width: '100%' }} />
              </Form.Item>

              <Form.Item
                name="smtpUseStartTls"
                label="使用 STARTTLS"
                valuePropName="checked"
                style={{ flex: 1 }}
              >
                <Switch />
              </Form.Item>
            </Space>

            <Form.Item name="smtpUser" label="账号">
              <Input placeholder="留空表示不认证" autoComplete="off" />
            </Form.Item>

            <Form.Item
              name="smtpPassword"
              label="密码"
              extra={
                settings.data?.smtp.hasPassword ? '已保存密码，留空表示不修改。' : '尚未保存密码。'
              }
            >
              <Input.Password placeholder="留空表示不修改" autoComplete="new-password" />
            </Form.Item>

            <Form.Item
              name="smtpFrom"
              label="发件人"
              rules={[{ required: true, message: '请填写发件人地址。' }]}
            >
              <Input placeholder="noreply@example.com" maxLength={256} />
            </Form.Item>
          </>
        )}

        <Divider />

        <PermissionGate permission="platform.settings.write" fallback="hidden">
          <Button type="primary" htmlType="submit" icon={<SaveOutlined />} loading={saving}>
            保存设置
          </Button>
        </PermissionGate>
      </Form>

      {settings.data?.smtp.enabled && (
        <PermissionGate permission="platform.settings.write" fallback="hidden">
          <>
            <Alert
              style={{ marginTop: 24 }}
              type="info"
              showIcon
              message="测试邮件使用已保存的配置发送，修改后请先保存。"
            />
            <Space style={{ marginTop: 12 }} wrap>
              <Input
                placeholder="收件地址"
                value={testTo}
                onChange={(event) => setTestTo(event.target.value)}
                maxLength={256}
                style={{ width: 220 }}
              />
              <Button icon={<SendOutlined />} onClick={handleTestEmail} loading={testing}>
                发送测试
              </Button>
            </Space>
          </>
        </PermissionGate>
      )}
    </div>
  );
}
