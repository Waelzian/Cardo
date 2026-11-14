import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  App as AntApp,
  Button,
  Card,
  Descriptions,
  Divider,
  Form,
  Input,
  InputNumber,
  Space,
  Steps,
  Switch,
  Typography,
} from 'antd';
import { ApiOutlined, SendOutlined } from '@ant-design/icons';
import { api, ApiError } from '../../api';
import type { SmtpSettingsInput, TestDatabaseResult } from '../../api/types';
import { useSetupStatus } from '../../hooks';

interface SetupFormValues {
  platformName: string;
  publicBaseUrl: string;
  userName: string;
  displayName: string;
  email: string;
  password: string;
  confirm: string;
  smtpEnabled: boolean;
  smtpHost: string;
  smtpPort: number;
  smtpUser: string;
  smtpPassword: string;
  smtpFrom: string;
  smtpUseStartTls: boolean;
  smtpTestTo: string;
}

const steps = [
  { title: '数据库', description: '连接检查' },
  { title: '平台', description: '名称与地址' },
  { title: '管理员', description: '初始账号' },
  { title: '邮件', description: '可选配置' },
];

function toSmtpInput(values: SetupFormValues): SmtpSettingsInput {
  return {
    enabled: true,
    host: values.smtpHost?.trim() ?? null,
    port: values.smtpPort ?? 587,
    user: values.smtpUser?.trim() || null,
    password: values.smtpPassword || null,
    from: values.smtpFrom?.trim() ?? null,
    useStartTls: values.smtpUseStartTls,
  };
}

export default function SetupPage() {
  const [current, setCurrent] = useState(0);
  const [form] = Form.useForm<SetupFormValues>();
  const [dbResult, setDbResult] = useState<TestDatabaseResult | null>(null);
  const [dbBusy, setDbBusy] = useState(false);
  const [emailBusy, setEmailBusy] = useState(false);
  const [submitting, setSubmitting] = useState(false);

  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const status = useSetupStatus();
  const { message } = AntApp.useApp();
  const smtpEnabled = Form.useWatch('smtpEnabled', form);

  const connected = dbResult?.success ?? status.data?.databaseConnected ?? false;
  const databaseVersion = dbResult?.serverVersion ?? status.data?.databaseVersion;

  async function handleTestDatabase() {
    setDbBusy(true);

    try {
      setDbResult(await api.testDatabase());
    } catch (error) {
      message.error(error instanceof Error ? error.message : '检测失败。');
    } finally {
      setDbBusy(false);
    }
  }

  async function handleNext() {
    if (current === 1) {
      await form.validateFields(['platformName', 'publicBaseUrl']);
    }

    if (current === 2) {
      await form.validateFields(['userName', 'displayName', 'email', 'password', 'confirm']);
    }

    setCurrent((value) => Math.min(value + 1, steps.length - 1));
  }

  async function handleTestEmail() {
    const values = await form.validateFields([
      'smtpHost',
      'smtpPort',
      'smtpFrom',
      'smtpTestTo',
    ]);

    setEmailBusy(true);

    try {
      const result = await api.testSetupEmail(toSmtpInput(values), values.smtpTestTo.trim());

      if (result.success) {
        message.success('测试邮件已发送，请查收。');
      } else {
        message.error(result.error ?? '发送失败。');
      }
    } catch (error) {
      message.error(error instanceof Error ? error.message : '发送失败。');
    } finally {
      setEmailBusy(false);
    }
  }

  async function handleFinish() {
    const values = form.getFieldsValue(true) as SetupFormValues;
    setSubmitting(true);

    try {
      await api.completeSetup({
        platformName: values.platformName.trim(),
        publicBaseUrl: values.publicBaseUrl.trim().replace(/\/+$/, ''),
        userName: values.userName.trim(),
        email: values.email?.trim() || null,
        displayName: values.displayName?.trim() || null,
        password: values.password,
        smtp: values.smtpEnabled ? toSmtpInput(values) : null,
      });

      await queryClient.invalidateQueries({ queryKey: ['setup-status'] });
      message.success('初始化完成，请使用刚创建的账号登录。');
      navigate('/login', { replace: true });
    } catch (error) {
      if (error instanceof ApiError && error.fieldErrors) {
        form.setFields(
          Object.entries(error.fieldErrors).map(([name, errors]) => ({
            name: (name === 'smtp.host' ? 'smtpHost' : name) as keyof SetupFormValues,
            errors,
          })),
        );
        message.error('请检查填写内容。');
      } else {
        message.error(error instanceof Error ? error.message : '初始化失败。');
      }
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <div className="centered-page">
      <Card className="setup-card">
        <div className="brand-title">
          <Typography.Title level={3}>初始化平台</Typography.Title>
          <Typography.Text type="secondary">
            首次部署需要完成以下步骤，完成后即可登录管理控制台。
          </Typography.Text>
        </div>

        <Steps current={current} items={steps} style={{ marginBottom: 28 }} />

        <Form
          form={form}
          layout="vertical"
          initialValues={{
            platformName: status.data?.platformName ?? 'MC609',
            publicBaseUrl: window.location.origin,
            smtpEnabled: false,
            smtpPort: 587,
            smtpUseStartTls: true,
          }}
        >
          {current === 0 && (
            <Space direction="vertical" size={16} style={{ width: '100%' }}>
              <Alert
                type={connected ? 'success' : 'warning'}
                showIcon
                message={connected ? '数据库连接正常' : '数据库暂不可用'}
                description={
                  connected
                    ? '平台将使用以下连接创建表结构。'
                    : status.data?.error ?? '请检查启动配置中的 ConnectionStrings:Default 后重试。'
                }
              />

              <Descriptions column={1} bordered size="small">
                <Descriptions.Item label="连接目标">
                  {status.data?.connectionTarget ?? '未配置'}
                </Descriptions.Item>
                <Descriptions.Item label="服务端版本">
                  {databaseVersion ?? '—'}
                </Descriptions.Item>
              </Descriptions>

              <Button icon={<ApiOutlined />} onClick={handleTestDatabase} loading={dbBusy}>
                检测连接
              </Button>
            </Space>
          )}

          {current === 1 && (
            <>
              <Form.Item
                name="platformName"
                label="平台名称"
                rules={[{ required: true, message: '请填写平台名称。' }]}
              >
                <Input placeholder="例如：企业统一身份认证" maxLength={64} />
              </Form.Item>

              <Form.Item
                name="publicBaseUrl"
                label="访问地址"
                rules={[{ required: true, message: '请填写访问地址。' }]}
                extra="对外访问的完整地址，例如 https://sso.example.com"
              >
                <Input placeholder="https://sso.example.com" />
              </Form.Item>
            </>
          )}

          {current === 2 && (
            <>
              <Form.Item
                name="userName"
                label="管理员登录名"
                rules={[{ required: true, message: '请填写登录名。' }]}
                extra="3 到 64 个字符，可使用字母、数字、点、下划线和连字符。"
              >
                <Input placeholder="admin" autoComplete="off" />
              </Form.Item>

              <Form.Item name="displayName" label="显示名称">
                <Input placeholder="平台管理员" maxLength={128} />
              </Form.Item>

              <Form.Item
                name="email"
                label="邮箱"
                rules={[{ type: 'email', message: '邮箱格式不正确。' }]}
              >
                <Input placeholder="admin@example.com" autoComplete="off" />
              </Form.Item>

              <Form.Item
                name="password"
                label="密码"
                rules={[
                  { required: true, message: '请填写密码。' },
                  { min: 10, message: '密码至少 10 个字符。' },
                ]}
                extra="至少 10 个字符，需要包含字母和数字。"
              >
                <Input.Password placeholder="设置初始密码" autoComplete="new-password" />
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
            </>
          )}

          {current === 3 && (
            <>
              <Alert
                type="info"
                showIcon
                style={{ marginBottom: 16 }}
                message="邮件服务用于发送邀请和密码重置链接，可以稍后在平台设置中配置。"
              />

              <Form.Item name="smtpEnabled" label="现在配置邮件服务" valuePropName="checked">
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

                  <Form.Item name="smtpPassword" label="密码">
                    <Input.Password placeholder="SMTP 密码" autoComplete="new-password" />
                  </Form.Item>

                  <Form.Item
                    name="smtpFrom"
                    label="发件人"
                    rules={[{ required: true, message: '请填写发件人地址。' }]}
                  >
                    <Input placeholder="noreply@example.com" />
                  </Form.Item>

                  <Divider />

                  <Form.Item
                    name="smtpTestTo"
                    label="测试收件地址"
                    rules={[{ type: 'email', message: '邮箱格式不正确。' }]}
                  >
                    <Input placeholder="填写后可先发一封测试邮件" />
                  </Form.Item>

                  <Button icon={<SendOutlined />} onClick={handleTestEmail} loading={emailBusy}>
                    发送测试邮件
                  </Button>
                </>
              )}
            </>
          )}
        </Form>

        <div className="setup-footer">
          <Button disabled={current === 0} onClick={() => setCurrent((value) => value - 1)}>
            上一步
          </Button>

          {current < steps.length - 1 ? (
            <Button type="primary" onClick={handleNext} disabled={current === 0 && !connected}>
              下一步
            </Button>
          ) : (
            <Button type="primary" onClick={handleFinish} loading={submitting}>
              完成初始化
            </Button>
          )}
        </div>
      </Card>
    </div>
  );
}
