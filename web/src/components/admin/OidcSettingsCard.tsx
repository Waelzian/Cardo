import {
  Alert,
  App as AntApp,
  Button,
  Card,
  Divider,
  Form,
  InputNumber,
  Space,
  Typography,
} from 'antd';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../api';
import type { OidcSettingsInfo } from '../../api/types';
import { useOidcSettings } from '../../hooks';

interface SettingsForm {
  accessTokenLifetimeSeconds: number;
  idTokenLifetimeSeconds: number;
  refreshTokenLifetimeDays: number;
  authorizationCodeLifetimeSeconds: number;
  deviceCodeLifetimeSeconds: number;
  devicePollIntervalSeconds: number;
}

export default function OidcSettingsCard() {
  const [form] = Form.useForm<SettingsForm>();
  const { message } = AntApp.useApp();
  const queryClient = useQueryClient();
  const settings = useOidcSettings();

  const save = useMutation({
    mutationFn: (values: SettingsForm) => api.oidcSettings.update(values),
    onSuccess: () => {
      message.success('令牌设置已保存。');
      queryClient.invalidateQueries({ queryKey: ['oidc-settings'] });
    },
    onError: (error) => message.error(error instanceof ApiError ? error.message : '保存失败。'),
  });

  const value = settings.data;

  return (
    <Card style={{ maxWidth: 860 }}>
      <Typography.Title level={5} style={{ marginTop: 0 }}>
        令牌与授权
      </Typography.Title>
      <Typography.Paragraph type="secondary">
        这些是平台默认值。客户端可以下浮，但不得超过平台上限；授权码和设备码的有效期不可由客户端覆盖。
      </Typography.Paragraph>

      <Alert
        type="info"
        showIcon
        style={{ marginBottom: 16 }}
        message="refresh token 默认与会话自然过期解耦"
        description="显式退出、停用或结束会话时仍会立即撤销。access token 保持短有效期，降低泄露后的可用窗口。"
      />

      {settings.isLoading || !value ? null : (
        <Form<SettingsForm>
          form={form}
          layout="vertical"
          requiredMark={false}
          key={`${value.accessTokenLifetimeSeconds}-${value.idTokenLifetimeSeconds}-${value.refreshTokenLifetimeDays}`}
          initialValues={value}
          onFinish={(values) => save.mutate(values)}
        >
          <Divider orientation="left">令牌</Divider>
          <Space size={16} wrap>
            <Form.Item name="accessTokenLifetimeSeconds" label="access token（秒）">
              <InputNumber
                min={60}
                max={value.maxAccessTokenLifetimeSeconds}
                step={60}
                style={{ width: 170 }}
              />
            </Form.Item>
            <Form.Item name="idTokenLifetimeSeconds" label="ID token（秒）">
              <InputNumber
                min={60}
                max={value.maxIdTokenLifetimeSeconds}
                step={60}
                style={{ width: 170 }}
              />
            </Form.Item>
            <Form.Item name="refreshTokenLifetimeDays" label="refresh token（天）">
              <InputNumber
                min={1}
                max={value.maxRefreshTokenLifetimeDays}
                style={{ width: 170 }}
              />
            </Form.Item>
          </Space>

          <Divider orientation="left">授权码与设备流</Divider>
          <Space size={16} wrap>
            <Form.Item name="authorizationCodeLifetimeSeconds" label="授权码（秒）">
              <InputNumber min={30} max={600} step={10} style={{ width: 170 }} />
            </Form.Item>
            <Form.Item name="deviceCodeLifetimeSeconds" label="设备码（秒）">
              <InputNumber min={60} max={1800} step={60} style={{ width: 170 }} />
            </Form.Item>
            <Form.Item name="devicePollIntervalSeconds" label="设备轮询间隔（秒）">
              <InputNumber min={1} max={60} style={{ width: 170 }} />
            </Form.Item>
          </Space>

          <Button type="primary" htmlType="submit" loading={save.isPending}>
            保存令牌设置
          </Button>
        </Form>
      )}

      {value ? (
        <Typography.Paragraph type="secondary" style={{ marginBottom: 0, marginTop: 12 }}>
          当前上限：access token {value.maxAccessTokenLifetimeSeconds} 秒、ID token{' '}
          {value.maxIdTokenLifetimeSeconds} 秒、refresh token {value.maxRefreshTokenLifetimeDays} 天。
        </Typography.Paragraph>
      ) : null}
    </Card>
  );
}
